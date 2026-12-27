using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using EFT.Quests;
using EFT.UI;
using SPTushonka.Reflection.Patching;
using UI.Tabs;
using UnityEngine;
using NativeQuestComparer = Il2CppSystem.Collections.Generic.IComparer<EFT.Quests.Quest>;
using NativeQuestList = Il2CppSystem.Collections.Generic.List<EFT.Quests.Quest>;
using QuestPredicate = Il2CppSystem.Func<EFT.Quests.Quest, bool>;

namespace QuestScreenOptimization;

[BepInPlugin(Id, "Moxxaart-QuestScreenOptimization", "1.0.0")]
[BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.HardDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.moxxaart.questscreenoptimization";
    private const int MinimumQuestCount = 32;
    private static Plugin instance = null!;

    private ConfigEntry<bool> enabledOnOpen = null!;
    private QuestFrameDriver driver = null!;
    private Opening? opening;
    private Opening? restore;
    private VirtualQuestList? active;
    private bool failed;
    private bool reportedUnsupportedLayout;

    public override void Load()
    {
        instance = this;
        enabledOnOpen = Config.Bind("General", "Enabled", true, "Use the optimized quest list on the next opening.");
        ModulePatch[] patches = [new ShowPatch(), new CaptureQuestListPatch(), new FilterPatch(), new SortPatch()];
        var applied = new Stack<ModulePatch>();
        try
        {
            driver = AddComponent<QuestFrameDriver>();
            foreach (var patch in patches)
            {
                patch.Enable();
                applied.Push(patch);
            }
            Log.LogInfo("Ready for SPT 5.0. Open Character > Tasks.");
        }
        catch (Exception error)
        {
            failed = true;
            while (applied.TryPop(out var patch))
                patch.Disable();
            Log.LogError($"Using the stock quest list because the patches could not be installed: {error}");
        }
    }

    internal static void Tick()
    {
        var plugin = instance;
        if (plugin.restore is { } restore)
        {
            plugin.restore = null;
            if (restore.Panel != null && restore.Panel.gameObject.activeInHierarchy)
            {
                try
                {
                    restore.Panel.Show(restore.Filter);
                }
                catch (Exception error)
                {
                    plugin.Log.LogError($"Could not reopen the stock quest list: {error}");
                }
            }
        }

        if (plugin.active is not { } list)
            return;
        try
        {
            if (list.IsOpen)
                list.RefreshViewport();
            else
                plugin.Close(list);
        }
        catch (Exception error)
        {
            plugin.RestoreStock(list, error);
        }
    }

    private void Begin(Opening context)
    {
        opening = context;
        restore = null;
        if (active is { } list)
            Close(list);
    }

    private void Capture(TasksFilterManager manager)
    {
        if (opening is not { } context || context.Captured != null || failed || !enabledOnOpen.Value ||
            context.Panel._isInRaid || manager.Pointer != context.Panel._filterManager?.Pointer)
            return;

        try
        {
            var native = manager._quests?.TryCast<NativeQuestList>();
            if (native == null || native.Count < MinimumQuestCount)
                return;
            if (!VirtualQuestList.TryGetLayout(context.Panel, out var layout))
            {
                if (!reportedUnsupportedLayout)
                    Log.LogWarning("Using the stock quest list because the task viewport layout is unsupported.");
                reportedUnsupportedLayout = true;
                return;
            }

            var full = new NativeQuestList(native.Count);
            var quests = new List<Quest>(native.Count);
            for (int index = 0; index < native.Count; index++)
            {
                var quest = native[index];
                full.Add(quest);
                quests.Add(quest);
            }

            // On 48982, Show passes this same temporary list to AddViewList after Validate.
            // Keep all candidates in the stock search manager and let AddViewList initialize an empty view.
            var list = new VirtualQuestList(context, quests, layout);
            manager._quests = full;
            context.Captured = list;
            native.Clear();
        }
        catch (Exception error)
        {
            failed = true;
            if (context.Captured == null)
                Log.LogWarning($"Could not prepare the optimized quest list: {error}");
            else
                RestoreStock(context.Captured, error);
        }
    }

    private void Finish(Opening context)
    {
        opening = context.Previous;
        int rows;
        int total;
        string mode;
        if (context.Captured is { } list)
        {
            try
            {
                active = list;
                list.Start(() => Close(list));
            }
            catch (Exception error)
            {
                RestoreStock(list, error);
                return;
            }

            rows = list.VisibleRows;
            total = list.TotalQuests;
            mode = "optimized";
        }
        else
        {
            rows = context.Panel._noActiveTasksObject.activeSelf ? 0 : context.Panel._questsViewList?.Views?.Count ?? 0;
            total = rows;
            mode = "stock";
        }

        double synchronousMs = Stopwatch.GetElapsedTime(context.Started).TotalMilliseconds;
        try
        {
            driver.MeasureOpening(context.Started, mode, synchronousMs, rows, total);
        }
        catch (Exception error)
        {
            Log.LogDebug($"Could not time the end of the quest screen frame: {error.Message}");
            Log.LogInfo($"Opened {mode} task list: {rows}/{total} rows, {synchronousMs:F1} ms in Show.");
        }
    }

    private void Close(VirtualQuestList list)
    {
        if (active == list)
            active = null;
        list.Dispose();
    }

    private void RestoreStock(VirtualQuestList list, Exception error)
    {
        failed = true;
        Log.LogWarning($"Reopening the stock quest list after an optimization error: {error}");
        Close(list);
        restore = list.Opening;
    }

    private VirtualQuestList? Find(TasksPanel panel) =>
        active is { } list && list.Opening.Panel.Pointer == panel.Pointer ? list : null;

    internal static void LogOpening(string mode, double synchronousMs, double frameMs, int rows, int total) =>
        instance.Log.LogInfo($"Opened {mode} task list: {rows}/{total} rows, " +
            $"{synchronousMs:F1} ms in Show, {frameMs:F1} ms through end of frame.");

    internal static void LogScrolling(int updates, int created, int reused, double longestMs) =>
        instance.Log.LogInfo($"Task scrolling: {updates} viewport updates, {created} new rows, " +
            $"{reused} reused rows, slowest viewport update {longestMs:F1} ms.");

    internal sealed class Opening(TasksPanel panel, QuestPredicate filter, Opening? previous)
    {
        public TasksPanel Panel { get; } = panel;
        public QuestPredicate Filter { get; } = filter;
        public Opening? Previous { get; } = previous;
        public long Started { get; } = Stopwatch.GetTimestamp();
        public VirtualQuestList? Captured { get; set; }
    }

    private sealed class ShowPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(TasksPanel).GetMethod(nameof(TasksPanel.Show), [typeof(QuestPredicate)])!;

        [PatchPrefix]
        private static void Prefix(TasksPanel __instance, QuestPredicate questsAdditionalFilter, out Opening? __state)
        {
            __state = null;
            if (__instance._isInRaid)
                return;

            __state = new Opening(__instance, questsAdditionalFilter, instance.opening);
            instance.Begin(__state);
        }

        [PatchPostfix]
        private static void Postfix(Opening? __state)
        {
            if (__state != null)
                instance.Finish(__state);
        }

        [PatchFinalizer]
        private static void Finalizer(Opening? __state, Exception? __exception)
        {
            if (__state == null || __exception == null)
                return;

            instance.opening = __state.Previous;
            if (__state.Captured is { } list)
                instance.RestoreStock(list, __exception);
        }
    }

    private sealed class CaptureQuestListPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(TasksFilterManager).GetMethod(nameof(TasksFilterManager.Validate))!;

        [PatchPostfix]
        private static void Postfix(TasksFilterManager __instance) => instance.Capture(__instance);
    }

    private sealed class FilterPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() => typeof(TasksPanel).GetMethod(nameof(TasksPanel.FilterSort))!;

        [PatchPrefix]
        private static bool Prefix(TasksPanel __instance)
        {
            if (instance.Find(__instance) is not { } list)
                return true;
            try
            {
                list.ApplyFilter();
            }
            catch (Exception error)
            {
                instance.RestoreStock(list, error);
            }
            return false;
        }
    }

    private sealed class SortPatch : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            typeof(TasksPanel).GetMethod(nameof(TasksPanel.Sort), [typeof(NativeQuestComparer), typeof(bool)])!;

        [PatchPrefix]
        private static bool Prefix(TasksPanel __instance, NativeQuestComparer comparer, bool sortAscend)
        {
            if (instance.Find(__instance) is not { } list)
                return true;
            try
            {
                list.ApplyOrder(comparer, sortAscend);
            }
            catch (Exception error)
            {
                instance.RestoreStock(list, error);
            }
            return false;
        }
    }
}

public sealed class QuestFrameDriver(IntPtr pointer) : MonoBehaviour(pointer)
{
    private void LateUpdate() => Plugin.Tick();

    internal void MeasureOpening(long started, string mode, double synchronousMs, int rows, int total) =>
        StartCoroutine(AtEndOfFrame(started, mode, synchronousMs, rows, total).WrapToIl2Cpp());

    private static IEnumerator AtEndOfFrame(long started, string mode, double synchronousMs, int rows, int total)
    {
        yield return new WaitForEndOfFrame();
        Plugin.LogOpening(mode, synchronousMs, Stopwatch.GetElapsedTime(started).TotalMilliseconds, rows, total);
    }
}
