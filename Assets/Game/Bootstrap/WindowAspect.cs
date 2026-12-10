using System;

namespace AstralOath.Client.Bootstrap
{
    public static class WindowAspect
    {
        public const int DefaultWidth = 2348;
        public const int DefaultHeight = 1320;
        public const int RatioWidth = 587;
        public const int RatioHeight = 330;

        public readonly struct Size
        {
            public Size(int width, int height) { Width = width; Height = height; }
            public int Width { get; }
            public int Height { get; }
        }

        public readonly struct Rect
        {
            public Rect(int left, int top, int right, int bottom)
            { Left = left; Top = top; Right = right; Bottom = bottom; }
            public int Left { get; }
            public int Top { get; }
            public int Right { get; }
            public int Bottom { get; }
            public long Width => (long)Right - Left;
            public long Height => (long)Bottom - Top;
        }

        // Client pixels, rounded to the nearest pixel while remaining within both bounds.
        public static Size Fit(int width, int height)
        {
            if (width <= 0 || height <= 0) return new Size(0, 0);
            return (long)width * RatioHeight <= (long)height * RatioWidth
                ? new Size(width, (int)RoundRatio(width, RatioHeight, RatioWidth))
                : new Size((int)RoundRatio(height, RatioWidth, RatioHeight), height);
        }

        // Width is authoritative; the requested height is replaced by the matching height.
        public static Size Normalize(int width, int height)
        {
            width = Math.Max(1, width);
            return new Size(width, (int)RoundRatio(width, RatioHeight, RatioWidth));
        }

        // edge is the Win32 WM_SIZING value (1..8). dragBegin stays fixed throughout the drag.
        // Frames are the total outer-minus-client dimensions for the window's current DPI.
        public static Rect Resize(Rect proposed, Rect dragBegin, int edge, int frameWidth, int frameHeight)
        {
            if (edge < 1 || edge > 8) throw new ArgumentOutOfRangeException(nameof(edge));
            if (frameWidth < 0) throw new ArgumentOutOfRangeException(nameof(frameWidth));
            if (frameHeight < 0) throw new ArgumentOutOfRangeException(nameof(frameHeight));

            long width = Math.Max(1, proposed.Width - frameWidth);
            long height = Math.Max(1, proposed.Height - frameHeight);
            bool fromWidth = edge == 1 || edge == 2;
            if (edge == 4 || edge == 5 || edge == 7 || edge == 8)
            {
                long startWidth = Math.Max(1, dragBegin.Width - frameWidth);
                long startHeight = Math.Max(1, dragBegin.Height - frameHeight);
                fromWidth = Math.Abs(width - startWidth) * RatioHeight >= Math.Abs(height - startHeight) * RatioWidth;
            }
            if (fromWidth) height = RoundRatio(width, RatioHeight, RatioWidth);
            else width = RoundRatio(height, RatioWidth, RatioHeight);

            bool toLeft = edge == 1 || edge == 4 || edge == 7;
            bool toTop = edge == 3 || edge == 4 || edge == 5;
            int anchorX = toLeft ? proposed.Right : proposed.Left;
            int anchorY = toTop ? proposed.Bottom : proposed.Top;
            long roomWidth = (toLeft ? (long)anchorX - int.MinValue : (long)int.MaxValue - anchorX) - frameWidth;
            long roomHeight = (toTop ? (long)anchorY - int.MinValue : (long)int.MaxValue - anchorY) - frameHeight;
            if (roomWidth <= 0 || roomHeight <= 0) throw new ArgumentOutOfRangeException(nameof(proposed));
            var size = width <= int.MaxValue && height <= int.MaxValue && width <= roomWidth && height <= roomHeight
                ? new Size((int)width, (int)height)
                : Fit((int)Math.Min(int.MaxValue, Math.Min(width, roomWidth)),
                    (int)Math.Min(int.MaxValue, Math.Min(height, roomHeight)));
            long outerWidth = (long)size.Width + frameWidth;
            long outerHeight = (long)size.Height + frameHeight;
            return new Rect(toLeft ? (int)(anchorX - outerWidth) : anchorX,
                toTop ? (int)(anchorY - outerHeight) : anchorY,
                toLeft ? anchorX : (int)(anchorX + outerWidth),
                toTop ? anchorY : (int)(anchorY + outerHeight));
        }

        private static long RoundRatio(long value, int numerator, int denominator)
            => Math.Max(1, (value * numerator + denominator / 2) / denominator);
    }
}
