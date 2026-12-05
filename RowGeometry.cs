using System;

namespace QuestScreenOptimization
{
    internal readonly struct RowGeometry
    {
        private readonly int count;
        private readonly float padding;
        private readonly float height;
        private readonly float spacing;
        private readonly int separator;
        private readonly float separatorHeight;
        private readonly int expanded;
        private readonly float extraHeight;

        public RowGeometry(int count, float padding, float height, float spacing, int separator,
            float separatorHeight, int expanded, float extraHeight)
        {
            this.count = count;
            this.padding = padding;
            this.height = height;
            this.spacing = spacing;
            this.separator = separator;
            this.separatorHeight = separatorHeight;
            this.expanded = expanded;
            this.extraHeight = extraHeight;
        }

        public (int First, int End) VisibleRange(float top, float bottom, int overscan)
        {
            int first = LowerBound(top, useBottom: true);
            int end = LowerBound(bottom, useBottom: false);
            return (Math.Max(0, first - overscan), Math.Min(count, end + overscan));
        }

        public float GapHeight(int rows) => rows * (height + spacing) - spacing;

        private int LowerBound(float edge, bool useBottom)
        {
            int first = 0;
            int end = count;
            while (first < end)
            {
                int index = first + (end - first) / 2;
                float position = padding + index * (height + spacing);
                if (separator >= 0 && index >= separator)
                    position += separatorHeight + spacing;
                if (expanded >= 0 && index > expanded)
                    position += extraHeight;
                if (useBottom)
                    position += height + (index == expanded ? extraHeight : 0);

                if (position < edge)
                    first = index + 1;
                else
                    end = index;
            }

            return first;
        }
    }
}
