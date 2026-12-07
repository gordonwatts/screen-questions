namespace ScreenQuestions.Core;

public readonly record struct SlideBounds(int X, int Y, int Width, int Height);

public static class SlideCrop
{
    public static SlideBounds? Find(byte[] bgra, int width, int height)
    {
        if (width < 160 || height < 120 || bgra.Length % 4 != 0 || bgra.Length / 4 != (long)width * height)
            return null;

        SlideBounds? match = null;
        var checkedBounds = new HashSet<SlideBounds>();
        // A pale slide usually has several scanlines that run from border to border.
        // A scanline proposes a rectangle, while the four edges confirm its boundaries.
        for (int y = 1; y < height - 1; y += Math.Max(1, height / 96))
        {
            int left = 0;
            while (left < width)
            {
                if (!IsPale(left, y))
                {
                    left++;
                    continue;
                }

                int right = left + 1;
                while (right < width && IsPale(right, y))
                    right++;

                int span = right - left;
                if (left > 0 && right < width && span >= width * 0.40)
                {
                    int inset = Math.Clamp(span / 100, 2, 8);
                    var firstEdge = VerticalSpan(left + inset, y);
                    var secondEdge = VerticalSpan(right - 1 - inset, y);
                    int slideHeight = firstEdge.Bottom - firstEdge.Top;
                    if (firstEdge == secondEdge && firstEdge.Top > 0 && firstEdge.Bottom < height &&
                        (long)span * slideHeight >= (long)width * height / 4 && IsSlideAspect(span, slideHeight))
                    {
                        var candidate = new SlideBounds(left, firstEdge.Top, span, slideHeight);
                        if (checkedBounds.Add(candidate) && HasSlideEdges(candidate) && HasContent(candidate))
                        {
                            if (match != null) return null;
                            match = candidate;
                        }
                    }
                }
                left = right;
            }
        }
        return match;

        (int Top, int Bottom) VerticalSpan(int x, int seedY)
        {
            var top = seedY;
            var bottom = seedY + 1;
            while (top > 0 && IsPale(x, top - 1))
                top--;
            while (bottom < height && IsPale(x, bottom))
                bottom++;
            return (top, bottom);
        }

        bool HasSlideEdges(SlideBounds bounds)
        {
            int right = bounds.X + bounds.Width - 1;
            int bottom = bounds.Y + bounds.Height - 1;
            int leftMatches = 0, rightMatches = 0, topMatches = 0, bottomMatches = 0;
            for (int i = 1; i <= 32; i++)
            {
                int x = bounds.X + bounds.Width * i / 33;
                int y = bounds.Y + bounds.Height * i / 33;
                if (IsPale(bounds.X, y) && IsContrasting(bounds.X - 1, y)) leftMatches++;
                if (IsPale(right, y) && IsContrasting(right + 1, y)) rightMatches++;
                if (IsPale(x, bounds.Y) && IsContrasting(x, bounds.Y - 1)) topMatches++;
                if (IsPale(x, bottom) && IsContrasting(x, bottom + 1)) bottomMatches++;
            }
            return leftMatches >= 29 && rightMatches >= 29 && topMatches >= 29 && bottomMatches >= 29;
        }

        bool HasContent(SlideBounds bounds)
        {
            // An empty light panel in the meeting UI does not count as a slide.
            int details = 0;
            for (int row = 1; row < 32; row++)
            {
                int y = bounds.Y + bounds.Height * row / 32;
                for (int column = 1; column < 32; column++)
                {
                    int x = bounds.X + bounds.Width * column / 32;
                    if (IsContrasting(x, y) && ++details == 6) return true;
                }
            }
            return false;
        }

        int DarkestChannel(int x, int y)
        {
            int pixel = (y * width + x) * 4;
            return Math.Min(bgra[pixel], Math.Min(bgra[pixel + 1], bgra[pixel + 2]));
        }

        bool IsPale(int x, int y) => DarkestChannel(x, y) >= 190;
        bool IsContrasting(int x, int y) => DarkestChannel(x, y) <= 145;
    }

    static bool IsSlideAspect(int width, int height)
    {
        double ratio = (double)width / height;
        return Math.Abs(ratio - 16.0 / 9) < 0.035 || Math.Abs(ratio - 16.0 / 10) < 0.035 ||
            Math.Abs(ratio - 4.0 / 3) < 0.035;
    }
}
