using System;
using System.Collections.Generic;
using System.Linq;
using EFT.Quests;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenOptimization
{
    internal sealed class VirtualQuestList : ViewList<Quest, NotesTask>
    {
        private const int Overscan = 3;
        private static readonly AccessTools.FieldRef<TasksPanel, FavoriteQuestManager> Favorites =
            AccessTools.FieldRefAccess<TasksPanel, FavoriteQuestManager>("_favoriteQuests");

        [ThreadStatic]
        internal static NotesTask? BindingRow;

        private readonly TasksPanel panel;
        private readonly NotesTask template;
        private readonly RectTransform content;
        private readonly ScrollRect scroll;
        private readonly RectTransform viewport;
        private readonly VerticalLayoutGroup layout;
        private readonly RectTransform separator;
        private readonly NotesTaskDescriptionShort description;
        private readonly Transform descriptionParent;
        private readonly Action<Quest, NotesTask> bind;
        private readonly Vector3[] viewportCorners = new Vector3[4];
        private readonly List<LayoutElement> gaps = new List<LayoutElement>();
        private readonly HashSet<Quest> keep = new HashSet<Quest>();
        private readonly List<Quest> obsolete = new List<Quest>();
        private List<Quest> order;
        private QuestListFrameDriver? driver;
        private int first = -1;
        private int end = -1;
        private int lastExpanded = -1;
        private int separatorIndex = -1;
        private float rowHeight;
        private bool dirty = true;
        private bool disposed;
        private int checkGeometryAtFrame;

        public bool IsVirtual { get; private set; } = true;

        public VirtualQuestList(TasksPanel panel, List<Quest> quests, NotesTask template, RectTransform content,
            ScrollRect scroll, VerticalLayoutGroup layout, RectTransform separator,
            NotesTaskDescriptionShort description, Action<Quest, NotesTask> bind)
            : base(Array.Empty<Quest>(), template, content, bind)
        {
            this.panel = panel;
            this.template = template;
            this.content = content;
            this.scroll = scroll;
            this.layout = layout;
            this.separator = separator;
            this.description = description;
            this.bind = bind;
            viewport = scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;
            descriptionParent = description.transform.parent;
            SortedItemsList.AddRange(quests);
            order = quests;
            rowHeight = MeasureHeight(template.RectTransform);
        }

        public void SetOrder(IEnumerable<Quest> quests)
        {
            order = quests.ToList();
            dirty = true;
        }

        public void Start()
        {
            if (driver != null || !IsVirtual || disposed)
                return;

            try
            {
                string? lastQuestId = ReadRememberedQuest();
                int restore = lastQuestId == null ? -1 : order.FindIndex(quest => quest.Id == lastQuestId);
                Refresh(restore);
                driver = scroll.gameObject.AddComponent<QuestListFrameDriver>();
                driver.List = this;
                checkGeometryAtFrame = Time.frameCount + 2;
                Plugin.ReportStarted(Views.Count, order.Count);
            }
            catch (Exception error)
            {
                FallBack(error);
            }
        }

        internal void OnFrame()
        {
            if (!IsVirtual || disposed)
                return;

            try
            {
                Refresh(-1);
                if (checkGeometryAtFrame != 0 && Time.frameCount >= checkGeometryAtFrame)
                {
                    checkGeometryAtFrame = 0;
                    float expected = rowHeight * order.Count + layout.spacing * (order.Count - 1);
                    if (content.rect.height < expected - 2 * rowHeight ||
                        scroll.content.rect.height <= viewport.rect.height)
                        throw new InvalidOperationException("The quest viewport did not resize for the full list.");
                }
            }
            catch (Exception error)
            {
                FallBack(error);
            }
        }

        private void Refresh(int restore)
        {
            if (order.Count == 0)
                return;

            if (dirty)
            {
                int favorites = order.Count(quest => Favorites(panel).IsFavorite(quest.Id));
                separatorIndex = favorites > 0 && favorites < order.Count ? favorites : -1;
            }

            Quest? expandedQuest = null;
            float expandedHeight = 0;
            RectTransform? collapsed = null;
            Transform? expandedTransform = description.gameObject.activeSelf ? description.transform.parent : null;
            foreach (var pair in Views)
            {
                var row = pair.Value;
                if (expandedTransform == row.transform)
                {
                    expandedQuest = pair.Key;
                    expandedHeight = MeasureHeight(row.RectTransform);
                }
                else if (collapsed == null)
                    collapsed = row.RectTransform;
            }
            if (collapsed != null)
            {
                float measured = MeasureHeight(collapsed);
                if (measured > 0 && Mathf.Abs(measured - rowHeight) > 0.25f)
                {
                    rowHeight = measured;
                    dirty = true;
                }
            }

            int expandedIndex = expandedQuest == null ? -1 : order.IndexOf(expandedQuest);
            var geometry = new RowGeometry(order.Count, layout.padding.top, rowHeight, layout.spacing, separatorIndex,
                MeasureHeight(separator), expandedIndex, Mathf.Max(0, expandedHeight - rowHeight));

            viewport.GetWorldCorners(viewportCorners);
            float top = content.rect.yMax - content.InverseTransformPoint(viewportCorners[1]).y;
            float bottom = content.rect.yMax - content.InverseTransformPoint(viewportCorners[0]).y;
            // A newly activated canvas can expose a zero-sized viewport until its first layout pass.
            if (bottom <= top)
                bottom = top + rowHeight * 10;

            var (visibleFirst, visibleEnd) = geometry.VisibleRange(top, bottom, Overscan);
            int pinned = expandedIndex >= 0 ? expandedIndex : restore;
            if (!dirty && visibleFirst == first && visibleEnd == end && pinned == lastExpanded)
                return;

            dirty = false;
            first = visibleFirst;
            end = visibleEnd;
            lastExpanded = pinned;
            Render(geometry, pinned);
        }

        private void Render(RowGeometry geometry, int expanded)
        {
            keep.Clear();
            for (int index = first; index < end; index++)
                keep.Add(order[index]);
            if (expanded >= 0)
                keep.Add(order[expanded]);

            obsolete.Clear();
            foreach (Quest quest in Views.Keys)
            {
                if (!keep.Contains(quest))
                    obsolete.Add(quest);
            }
            foreach (Quest quest in obsolete)
                DropRow(quest);

            int gapIndex = 0;
            int skipped = 0;
            separator.gameObject.SetActive(separatorIndex >= 0);
            for (int index = 0; index < order.Count; index++)
            {
                if (index == separatorIndex)
                {
                    FlushGap(ref gapIndex, ref skipped, geometry);
                    separator.SetAsLastSibling();
                }

                if ((index >= first && index < end) || index == expanded)
                {
                    FlushGap(ref gapIndex, ref skipped, geometry);
                    GetRow(order[index]).transform.SetAsLastSibling();
                }
                else
                {
                    skipped++;
                }
            }
            FlushGap(ref gapIndex, ref skipped, geometry);

            for (int index = gapIndex; index < gaps.Count; index++)
                gaps[index].gameObject.SetActive(false);
        }

        private void FlushGap(ref int gapIndex, ref int skipped, RowGeometry geometry)
        {
            if (skipped == 0)
                return;

            if (gapIndex == gaps.Count)
            {
                var gapObject = new GameObject("Offscreen quest rows", typeof(RectTransform), typeof(LayoutElement));
                gapObject.transform.SetParent(content, false);
                gaps.Add(gapObject.GetComponent<LayoutElement>());
            }
            var gap = gaps[gapIndex++];
            float height = geometry.GapHeight(skipped);
            gap.minHeight = height;
            gap.preferredHeight = height;
            gap.flexibleHeight = 0;
            ((RectTransform)gap.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            gap.gameObject.SetActive(true);
            gap.transform.SetAsLastSibling();
            skipped = 0;
        }

        private NotesTask GetRow(Quest quest)
        {
            if (Views.TryGetValue(quest, out var row))
                return row;

            row = Object.Instantiate(template, content, false);
            var previous = BindingRow;
            BindingRow = row;
            try
            {
                bind(quest, row);
                Views.Add(quest, row);
                return row;
            }
            catch
            {
                row.gameObject.SetActive(false);
                Object.Destroy(row.gameObject);
                throw;
            }
            finally
            {
                BindingRow = previous;
            }
        }

        private void DropRow(Quest quest)
        {
            NotesTask row = Views[quest];
            row.Close();
            if (description.transform.parent == row.transform)
                description.transform.SetParent(descriptionParent, false);
            Views.Remove(quest);
            Object.Destroy(row.gameObject);
        }

        private float MeasureHeight(RectTransform element)
        {
            float preferred = layout.childControlHeight ? LayoutUtility.GetPreferredHeight(element) : 0;
            return preferred > 0 ? preferred : element.rect.height;
        }

        private static string? ReadRememberedQuest()
        {
            var patch = Harmony.GetPatchInfo(AccessTools.Method(typeof(NotesTask), nameof(NotesTask.Show)))?.Postfixes
                .FirstOrDefault(item => item.PatchMethod.DeclaringType?.FullName == "UIFixes.ScrollPatches+OpenLastTaskPatch");
            var type = patch?.PatchMethod.DeclaringType;
            return type == null ? null : AccessTools.Field(type, "LastQuestId")?.GetValue(null) as string;
        }

        private void FallBack(Exception error)
        {
            Plugin.ReportFailure(error);
            IsVirtual = false;
            RemoveVirtualLayout();
            try
            {
                foreach (Quest quest in order)
                    GetRow(quest);
                UpdateOrder(order);
                panel.ValidateFavoriteQuestSeparator();
            }
            catch (Exception restoreError)
            {
                Plugin.ReportFailure(restoreError);
            }
        }

        private void RemoveVirtualLayout()
        {
            if (driver != null)
            {
                driver.List = null;
                Object.Destroy(driver);
                driver = null;
            }
            foreach (var gap in gaps)
            {
                if (gap == null)
                    continue;
                gap.gameObject.SetActive(false);
                Object.Destroy(gap.gameObject);
            }
            gaps.Clear();
        }

        public override void Dispose()
        {
            if (disposed)
                return;

            disposed = true;
            RemoveVirtualLayout();
            if (separator != null)
                separator.gameObject.SetActive(false);
            base.Dispose();
            if (description != null)
            {
                description.gameObject.SetActive(false);
                Object.Destroy(description.gameObject);
            }
        }
    }

    [DefaultExecutionOrder(100)]
    internal sealed class QuestListFrameDriver : MonoBehaviour
    {
        internal VirtualQuestList? List;

        private void LateUpdate() => List?.OnFrame();
    }
}
