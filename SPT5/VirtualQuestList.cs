using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using EFT.Quests;
using EFT.UI;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;
using NativeQuestComparer = Il2CppSystem.Collections.Generic.IComparer<EFT.Quests.Quest>;
using NativeQuestList = Il2CppSystem.Collections.Generic.List<EFT.Quests.Quest>;
using Object = UnityEngine.Object;

namespace QuestScreenOptimization;

internal sealed class VirtualQuestList(Plugin.Opening opening, List<Quest> quests, VirtualQuestList.Layout layout)
{
    private const int Overscan = 3;
    private readonly List<LayoutElement> gaps = [];
    private readonly Dictionary<string, Row> rows = new(StringComparer.Ordinal);
    private readonly Stack<RowSlot> idleRows = new();
    private readonly HashSet<string> keep = new(StringComparer.Ordinal);
    private readonly List<string> obsolete = [];
    private readonly List<int> visible = [];
    private readonly List<QuestEntry> order = [];
    private ViewList<Quest, NotesTask> nativeViews = null!;
    private NotesTaskDescriptionShort description = null!;
    private Transform descriptionParent = null!;
    private Il2CppSystem.Action<RectTransform> selected = null!;
    private float rowHeight = layout.RowHeight;
    private float separatorHeight = layout.SeparatorHeight;
    private int favoriteCount;
    private int first = -1;
    private int end = -1;
    private int pinned = -1;
    private int verifyAtFrame;
    private int scrollUpdates;
    private int scrollCreated;
    private int scrollReused;
    private double slowestScrollMs;
    private bool dirty = true;
    private bool disposed;

    public Plugin.Opening Opening => opening;
    public int TotalQuests => quests.Count;
    public int VisibleRows => rows.Count;
    private TasksPanel Panel => opening.Panel;
    public bool IsOpen => !disposed && Panel != null && Panel.gameObject.activeInHierarchy && nativeViews.IsAlive &&
        Panel._questsViewList?.Pointer == nativeViews.Pointer;

    internal readonly record struct Layout(NotesTask Template, RectTransform Content, RectTransform Viewport,
        VerticalLayoutGroup Group, RectTransform Separator, float RowHeight, float SeparatorHeight);

    private readonly record struct QuestEntry(Quest Quest, string Id, bool Favorite, bool Available);
    private readonly record struct RowSlot(NotesTask View, Toggle? Toggle);
    private readonly record struct Row(Quest Quest, RowSlot Slot)
    {
        public NotesTask View => Slot.View;
    }

    public static bool TryGetLayout(TasksPanel panel, out Layout result)
    {
        result = default;
        var content = panel._notesTaskContent;
        var scroll = panel._scrollRect;
        var template = panel._notesTaskTemplate;
        var separator = panel._favoriteQuestSeparator?.TryCast<RectTransform>();
        if (content == null || scroll == null || template == null || separator == null ||
            separator.parent != content || scroll.content == null || !scroll.vertical ||
            (content != scroll.content && !content.IsChildOf(scroll.content)))
            return false;

        var group = content.GetComponent<VerticalLayoutGroup>();
        if (group == null || !group.isActiveAndEnabled || group.reverseArrangement || group.spacing < 0 ||
            (group.childScaleHeight && !Mathf.Approximately(template.transform.localScale.y, 1)))
            return false;

        var viewport = scroll.viewport != null ? scroll.viewport : scroll.transform.TryCast<RectTransform>();
        var templateRect = template.RectTransform;
        if (viewport == null || templateRect == null)
            return false;

        float height = Measure(templateRect, group);
        if (height <= 0)
            return false;
        result = new Layout(template, content, viewport, group, separator, height, Measure(separator, group));
        return true;
    }

    public void Start(Action onClose)
    {
        nativeViews = Panel._questsViewList;
        description = Panel._description;
        if (nativeViews == null || !nativeViews.IsAlive || nativeViews.Views == null ||
            nativeViews.SortedItemsList == null || nativeViews.Views.Count != 0 || description == null)
            throw new InvalidOperationException("The task panel did not initialize an empty native view.");

        descriptionParent = description.transform.parent;
        selected = new Action<RectTransform>(Panel.TaskSelectedHandler);
        Il2CppSystem.Action closeAction = onClose;
        Panel.UI.AddDisposable(closeAction);
        ApplyFilter();
        verifyAtFrame = Time.frameCount + 4;
    }

    public void ApplyFilter()
    {
        var filter = Panel._filterManager;
        if (filter.FilterMask is { Count: > 0 })
        {
            ApplyOrder(filter.Comparer.Cast<NativeQuestComparer>(), true);
            return;
        }

        var type = Panel._sortType;
        var comparer = type switch
        {
            EQuestsSortType.Trader or EQuestsSortType.Type or EQuestsSortType.Task =>
                new QuestStringFieldComparer(type, false).Cast<NativeQuestComparer>(),
            EQuestsSortType.Location => Panel._questLocationComparer.Cast<NativeQuestComparer>(),
            EQuestsSortType.Status => Panel._questStatusComparer.Cast<NativeQuestComparer>(),
            EQuestsSortType.Progress => Panel._questProgressComparer.Cast<NativeQuestComparer>(),
            EQuestsSortType.TierAccessory => Panel._questTierAccessoryComparer.Cast<NativeQuestComparer>(),
            _ => throw new InvalidOperationException($"Unsupported quest sort column {type}.")
        };
        ApplyOrder(comparer, Panel._sortAscend);
    }

    public void ApplyOrder(NativeQuestComparer comparer, bool sortAscend)
    {
        var filter = Panel._filterManager;
        var sorted = new NativeQuestList(quests.Count);
        foreach (var quest in quests)
        {
            if (filter.Filter(quest))
                sorted.Add(quest);
        }

        sorted.Sort(comparer);
        if (sortAscend)
            sorted.Reverse();

        var favorites = Panel._favoriteQuests;
        var availability = Panel._questsAvailability;
        var entries = new List<QuestEntry>(sorted.Count);
        for (int index = 0; index < sorted.Count; index++)
        {
            var quest = sorted[index];
            string id = quest.Id;
            entries.Add(new QuestEntry(quest, id, favorites.IsFavorite(id), availability[quest]));
        }

        order.Clear();
        order.AddRange(entries.OrderByDescending(entry => entry.Favorite).ThenByDescending(entry => entry.Available));
        favoriteCount = entries.Count(entry => entry.Favorite);
        Panel._emptyFilterResultObject.SetActive(order.Count == 0);
        var mask = filter.FilterMask;
        description.SetMask(mask);
        foreach (var row in rows.Values)
            row.View.SetMarkMask(mask);

        dirty = true;
        RefreshViewport();
    }

    public void RefreshViewport()
    {
        string? expandedId = null;
        float addedHeight = 0;
        RectTransform? collapsed = null;
        var expandedParent = description.gameObject.activeSelf ? description.transform.parent : null;
        foreach (var pair in rows)
        {
            var row = pair.Value.View;
            if (row.transform == expandedParent)
            {
                expandedId = pair.Key;
                addedHeight = Measure(row.RectTransform, layout.Group);
            }
            else if (collapsed == null)
                collapsed = row.RectTransform;
        }

        if (collapsed != null)
        {
            float height = Measure(collapsed, layout.Group);
            if (height > 0 && Mathf.Abs(height - rowHeight) > 0.25f)
            {
                rowHeight = height;
                dirty = true;
            }
        }

        int expanded = expandedId == null ? -1 : order.FindIndex(quest => quest.Id == expandedId);
        int separator = favoriteCount > 0 && favoriteCount < order.Count ? favoriteCount : -1;
        if (separator >= 0)
            layout.Separator.gameObject.SetActive(true);
        float measuredSeparator = Measure(layout.Separator, layout.Group);
        if (measuredSeparator > 0 && Mathf.Abs(measuredSeparator - separatorHeight) > 0.25f)
        {
            separatorHeight = measuredSeparator;
            dirty = true;
        }

        var geometry = new RowGeometry(order.Count, layout.Group.padding.top, rowHeight,
            layout.Group.spacing, separator, separatorHeight, expanded, Mathf.Max(0, addedHeight - rowHeight));
        var viewport = layout.Viewport.rect;
        float contentTop = layout.Content.rect.yMax;
        float top = contentTop - layout.Content.InverseTransformPoint(
            layout.Viewport.TransformPoint(new Vector3(0, viewport.yMax, 0))).y;
        float bottom = contentTop - layout.Content.InverseTransformPoint(
            layout.Viewport.TransformPoint(new Vector3(0, viewport.yMin, 0))).y;
        if (bottom <= top || (rows.Count == 0 && order.Count > 0 && top >= order.Count * rowHeight))
        {
            top = 0;
            bottom = viewport.height > 0 ? viewport.height : rowHeight * 10;
        }

        var (nextFirst, nextEnd) = geometry.VisibleRange(top, bottom, Overscan);
        if (dirty || nextFirst != first || nextEnd != end || expanded != pinned)
        {
            bool scrolling = !dirty && expanded == pinned && verifyAtFrame == 0;
            long started = scrolling ? Stopwatch.GetTimestamp() : 0;
            first = nextFirst;
            end = nextEnd;
            pinned = expanded;
            dirty = false;
            Render(geometry, separator, scrolling);
            if (scrolling)
            {
                scrollUpdates++;
                slowestScrollMs = Math.Max(slowestScrollMs, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }
        }
        else if (verifyAtFrame != 0 && Time.frameCount >= verifyAtFrame)
        {
            verifyAtFrame = 0;
            if (order.Count >= 32 && layout.Content.rect.height < geometry.GapHeight(order.Count - 2))
                throw new InvalidOperationException("The quest scroll content did not expand to the height of the list.");
        }
    }

    private void Render(RowGeometry geometry, int separator, bool scrolling)
    {
        visible.Clear();
        if (pinned >= 0 && pinned < first)
            visible.Add(pinned);
        for (int index = first; index < end; index++)
            visible.Add(index);
        if (pinned >= end && pinned >= 0)
            visible.Add(pinned);

        keep.Clear();
        foreach (int index in visible)
            keep.Add(order[index].Id);
        obsolete.Clear();
        foreach (var id in rows.Keys)
        {
            if (!keep.Contains(id))
                obsolete.Add(id);
        }
        foreach (string id in obsolete)
            DropRow(id);

        var nativeOrder = nativeViews.SortedItemsList;
        nativeOrder.Clear();
        int gapIndex = 0;
        int position = 0;
        int pendingSeparator = separator;
        layout.Separator.gameObject.SetActive(separator >= 0);
        foreach (int index in visible)
        {
            PlaceGapUntil(index);
            var row = GetRow(order[index], scrolling);
            nativeOrder.Add(row.Quest);
            row.View.transform.SetAsLastSibling();
            position = index + 1;
        }
        PlaceGapUntil(order.Count);

        for (int index = gapIndex; index < gaps.Count; index++)
            gaps[index].gameObject.SetActive(false);
        LayoutRebuilder.MarkLayoutForRebuild(layout.Content);

        void PlaceGapUntil(int target)
        {
            if (pendingSeparator >= position && pendingSeparator <= target)
            {
                PlaceGap(pendingSeparator - position, geometry, ref gapIndex);
                layout.Separator.SetAsLastSibling();
                position = pendingSeparator;
                pendingSeparator = -1;
            }
            PlaceGap(target - position, geometry, ref gapIndex);
        }
    }

    private void PlaceGap(int count, RowGeometry geometry, ref int gapIndex)
    {
        if (count <= 0)
            return;
        if (gapIndex == gaps.Count)
        {
            var gapObject = new GameObject("Offscreen task rows", Il2CppType.Of<RectTransform>(), Il2CppType.Of<LayoutElement>());
            gapObject.transform.SetParent(layout.Content, false);
            gaps.Add(gapObject.GetComponent<LayoutElement>());
        }

        var gap = gaps[gapIndex++];
        float height = geometry.GapHeight(count);
        gap.minHeight = height;
        gap.preferredHeight = height;
        gap.flexibleHeight = 0;
        gap.transform.Cast<RectTransform>().SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        gap.gameObject.SetActive(true);
        gap.transform.SetAsLastSibling();
    }

    private Row GetRow(QuestEntry entry, bool scrolling)
    {
        if (rows.TryGetValue(entry.Id, out var row))
            return row;

        RowSlot slot = default;
        // The stock Show returns early without rebinding rows for quests with no conditions.
        bool reuse = idleRows.Count != 0 &&
            Il2CppSystem.Linq.Enumerable.Any(entry.Quest.NecessaryConditions) && idleRows.TryPop(out slot);
        var view = reuse ? slot.View : Object.Instantiate(layout.Template, layout.Content, false);
        try
        {
            if (!reuse)
                slot = new RowSlot(view, view.GetComponent<Toggle>());
            if (reuse && view._traderAvatar != null && layout.Template._traderAvatar != null)
                view._traderAvatar.sprite = layout.Template._traderAvatar.sprite;
            view.Show(entry.Quest, Panel._session, Panel._inventoryController, Panel._questController,
                description, Panel._favoriteQuests, entry.Available);
            view.add_OnSelected(selected);
            view.SetMarkMask(Panel._filterManager.FilterMask);
            row = new Row(entry.Quest, slot);
            nativeViews.Views.Add(entry.Quest, view);
            rows.Add(entry.Id, row);
            if (scrolling)
            {
                if (reuse)
                    scrollReused++;
                else
                    scrollCreated++;
            }
            return row;
        }
        catch
        {
            view.gameObject.SetActive(false);
            Object.Destroy(view.gameObject);
            throw;
        }
    }

    private void DropRow(string id)
    {
        var row = rows[id];
        var view = row.View;
        view.remove_OnSelected(selected);
        if (description.transform.parent == view.transform)
        {
            view.HideTask();
            description.transform.SetParent(descriptionParent, false);
        }
        view.Close();
        if (row.Slot.Toggle != null && row.Slot.Toggle.isOn)
            row.Slot.Toggle.SetIsOnWithoutNotify(false);
        nativeViews.Views.Remove(row.Quest);
        rows.Remove(id);
        if (view._quest?.Pointer == row.Quest.Pointer)
            idleRows.Push(row.Slot);
        else
            Object.Destroy(view.gameObject);
    }

    private static float Measure(RectTransform rect, VerticalLayoutGroup group)
    {
        float preferred = group.childControlHeight ? LayoutUtility.GetPreferredHeight(rect) : 0;
        return preferred > 0 ? preferred : rect.rect.height;
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        foreach (var gap in gaps)
        {
            if (gap == null)
                continue;
            gap.gameObject.SetActive(false);
            Object.Destroy(gap.gameObject);
        }
        gaps.Clear();
        while (idleRows.TryPop(out var row))
        {
            if (row.View != null)
                Object.Destroy(row.View.gameObject);
        }
        rows.Clear();
        if (layout.Separator != null)
            layout.Separator.gameObject.SetActive(false);
        if (scrollUpdates > 0)
            Plugin.LogScrolling(scrollUpdates, scrollCreated, scrollReused, slowestScrollMs);
    }
}
