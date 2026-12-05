using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT.Quests;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenOptimization
{
    [BepInPlugin(Id, "Moxxaart-QuestScreenOptimization", "0.1.1")]
    [BepInDependency("xyz.drakia.tasklistfixes", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(TaskSearchId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string Id = "com.moxxaart.questscreenoptimization";
        private const string TaskSearchId = "com.hj.tasksearch";
        private const string TaskListFixesSortType = "DrakiaXYZ.TaskListFixes.TasksPanelSortPatch";
        private const int MinimumQuestCount = 32;

        private static readonly MethodInfo NativeSort = AccessTools.Method(typeof(TasksPanel), nameof(TasksPanel.Sort));
        private static readonly AccessTools.FieldRef<TasksPanel, ViewList<Quest, NotesTask>> QuestList =
            AccessTools.FieldRefAccess<TasksPanel, ViewList<Quest, NotesTask>>("_questsViewList");
        private static Plugin? instance;
        private readonly Harmony harmony = new Harmony(Id);
        private ConfigEntry<bool> enabledOnOpen = null!;
        private MethodInfo? taskListFixesSort;
        private string? lastFallbackReason;

        private void Awake()
        {
            enabledOnOpen = Config.Bind("General", "Enabled", true, "Use the optimized quest list on the next opening.");
            instance = this;
            try
            {
                taskListFixesSort = Harmony.GetPatchInfo(NativeSort)?.Prefixes
                    .Select(patch => patch.PatchMethod)
                    .SingleOrDefault(method => method.DeclaringType?.FullName == TaskListFixesSortType);

                Patch(NativeSort, transpiler: nameof(RewriteOrder));
                if (taskListFixesSort != null)
                    Patch(taskListFixesSort, transpiler: nameof(RewriteOrder));

                var binder = AccessTools.Method(AccessTools.Inner(typeof(TasksPanel), "CG_ShowQuests"), "method_1");
                Patch(binder, transpiler: nameof(RewriteRowCleanup));
                Patch(AccessTools.Method(typeof(TasksPanel), nameof(TasksPanel.ValidateFavoriteQuestSeparator)),
                    prefix: nameof(UseNativeSeparator));
                Patch(AccessTools.Method(typeof(TasksPanel), nameof(TasksPanel.ShowQuests)),
                    transpiler: nameof(RewriteListCreation), postfix: nameof(StartList));
                Logger.LogInfo("Ready. Large task lists create visible rows on demand.");
            }
            catch (Exception error)
            {
                harmony.UnpatchSelf();
                instance = null;
                Logger.LogWarning($"Using the stock task list: {error}");
            }
        }

        private void Patch(MethodBase method, string? prefix = null, string? postfix = null, string? transpiler = null)
        {
            HarmonyMethod? Resolve(string? name) => name == null ? null :
                new HarmonyMethod(AccessTools.DeclaredMethod(typeof(Plugin), name)) { priority = Priority.Last };

            harmony.Patch(method, prefix: Resolve(prefix), postfix: Resolve(postfix), transpiler: Resolve(transpiler));
        }

        private static IEnumerable<CodeInstruction> RewriteListCreation(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            CodeInstruction call = instructions.Single(instruction =>
                instruction.opcode == OpCodes.Callvirt && instruction.operand is MethodInfo method &&
                method.DeclaringType == typeof(UIParent) && method.Name == nameof(UIParent.AddViewList) &&
                method.IsGenericMethod && method.GetGenericArguments().SequenceEqual(new[] { typeof(Quest), typeof(NotesTask) }));

            // The original arguments are already on the stack. Pass the owning panel as well.
            int index = instructions.IndexOf(call);
            if (call.blocks.Count != 0)
                throw new InvalidOperationException("Unexpected exception block on the quest list call.");
            call.opcode = OpCodes.Ldarg_0;
            call.operand = null;
            instructions.Insert(index + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.DeclaredMethod(typeof(Plugin), nameof(CreateList))));
            return instructions;
        }

        private static IEnumerable<CodeInstruction> RewriteOrder(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            CodeInstruction call = instructions.Single(instruction =>
                instruction.opcode == OpCodes.Callvirt && instruction.operand is MethodInfo method &&
                method.DeclaringType == typeof(TemplateList<Quest, NotesTask>) &&
                method.Name == nameof(TemplateList<Quest, NotesTask>.UpdateOrder));
            call.opcode = OpCodes.Call;
            call.operand = AccessTools.DeclaredMethod(typeof(Plugin), nameof(ApplyOrder));
            return instructions;
        }

        private static IEnumerable<CodeInstruction> RewriteRowCleanup(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            var addCleanup = AccessTools.Method(typeof(CompositeDisposable), nameof(CompositeDisposable.AddDisposable),
                new[] { typeof(Action) });
            CodeInstruction call = instructions.Single(instruction => instruction.Calls(addCleanup));
            call.opcode = OpCodes.Call;
            call.operand = AccessTools.DeclaredMethod(typeof(Plugin), nameof(RegisterRowCleanup));
            return instructions;
        }

        private static ViewList<Quest, NotesTask> CreateList(UIParent owner, IEnumerable<Quest> source,
            NotesTask template, Transform container, Action<Quest, NotesTask> bind, TasksPanel panel)
        {
            var plugin = instance;
            if (plugin == null || !plugin.enabledOnOpen.Value || TasksPanel.InRaid() ||
                !(source is List<Quest> quests) || quests.Count < MinimumQuestCount)
                return owner.AddViewList(source, template, container, bind);

            var scroll = panel._scrollRect;
            var content = container as RectTransform;
            var separator = panel._favoriteQuestSeparator as RectTransform;
            var layout = content != null ? content.GetComponent<VerticalLayoutGroup>() : null;
            string? reason = plugin.GetConflict();
            if (reason == null && (content == null || scroll == null || scroll.content == null ||
                (scroll.content != content && !content.IsChildOf(scroll.content)) || !scroll.vertical ||
                layout == null || !layout.isActiveAndEnabled || layout.reverseArrangement ||
                (layout.childScaleHeight && !Mathf.Approximately(template.transform.localScale.y, 1)) ||
                layout.spacing < 0 || separator == null || separator.parent != content ||
                template.RectTransform.rect.height <= 0))
                reason = $"unsupported quest layout (vertical group={layout != null}, separator in list={separator != null && separator.parent == content})";

            if (reason != null)
            {
                plugin.ReportFallback(reason);
                return owner.AddViewList(source, template, container, bind);
            }

            var description = AccessTools.Field(bind.Target?.GetType(), "description")?.GetValue(bind.Target) as NotesTaskDescriptionShort;
            if (description == null)
            {
                plugin.ReportFallback("the native quest details panel could not be identified");
                return owner.AddViewList(source, template, container, bind);
            }

            var list = new VirtualQuestList(panel, quests, template, content!, scroll!, layout!, separator!, description, bind);
            return owner.AddDisposable(list);
        }

        private string? GetConflict()
        {
            if (Chainloader.PluginInfos.TryGetValue(TaskSearchId, out var search))
            {
                var config = search.Instance?.Config;
                if (config == null || !config.TryGetEntry<bool>("1. General", "Enabled", out var enabled) || enabled.Value)
                    return "TaskSearch is enabled";
            }

            var prefixes = Harmony.GetPatchInfo(NativeSort)?.Prefixes;
            if (prefixes != null && prefixes.Any(patch => patch.PatchMethod.ReturnType == typeof(bool) &&
                patch.PatchMethod != taskListFixesSort))
                return "another mod replaces quest sorting";

            return null;
        }

        private static void ApplyOrder(TemplateList<Quest, NotesTask> list, IEnumerable<Quest> quests)
        {
            if (list is VirtualQuestList optimized && optimized.IsVirtual)
                optimized.SetOrder(quests);
            else
                list.UpdateOrder(quests);
        }

        private static void RegisterRowCleanup(CompositeDisposable owner, Action cleanup)
        {
            var row = VirtualQuestList.BindingRow;
            if (row != null)
                row.AddDisposable(cleanup);
            else
                owner.AddDisposable(cleanup);
        }

        private static bool UseNativeSeparator(TasksPanel __instance) =>
            !(QuestList(__instance) is VirtualQuestList list && list.IsVirtual);

        private static void StartList(TasksPanel __instance)
        {
            if (QuestList(__instance) is VirtualQuestList list && list.IsAlive)
                list.Start();
        }

        internal static void ReportStarted(int visible, int total) =>
            instance?.Logger.LogInfo($"Opened {total} quests with {visible} native rows.");

        internal static void ReportFailure(Exception error) =>
            instance?.Logger.LogWarning($"Restoring the stock quest list: {error}");

        private void ReportFallback(string reason)
        {
            if (lastFallbackReason == reason)
                return;

            lastFallbackReason = reason;
            Logger.LogInfo($"Using the stock quest list: {reason}.");
        }
    }
}
