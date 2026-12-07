using ScreenQuestions.Core;

internal static class SlideCropChecks
{
    public static void Run(Action<bool, string> check)
    {
        var wideSlide = new SlideBounds(72, 36, 960, 540);
        var wideMeeting = new Frame(1440, 620, (127, 25, 46));
        wideMeeting.DrawSlide(wideSlide);
        for (int row = 0; row < 3; row++)
            for (int column = 0; column < 3; column++)
                wideMeeting.Fill(new(1110 + column * 95, 156 + row * 75, 74, 56), (208, 202, 215));
        check(wideMeeting.Detect() == wideSlide, "wide slide with a grid of participant tiles");

        var standardSlide = new SlideBounds(14, 110, 680, 510);
        var standardMeeting = new Frame(1080, 720, (30, 30, 32));
        standardMeeting.DrawSlide(standardSlide);
        for (int row = 0; row < 5; row++)
            standardMeeting.Fill(new(710, 120 + row * 96, 104, 82), (17, 71, 128));
        standardMeeting.Fill(new(840, 50, 232, 620), (250, 250, 247));
        check(standardMeeting.Detect() == standardSlide, "4:3 slide next to a participant strip and pale sidebar");

        var letterboxedSlide = new SlideBounds(120, 75, 800, 500);
        var letterboxedMeeting = new Frame(1280, 640, (52, 60, 77));
        letterboxedMeeting.DrawSlide(letterboxedSlide);
        check(letterboxedMeeting.Detect() == letterboxedSlide, "16:10 slide with space on all sides");

        var overlapping = new Frame(1440, 620, (30, 30, 32));
        overlapping.DrawSlide(wideSlide);
        overlapping.Fill(new(20, 540, 180, 30), (10, 10, 10));
        check(overlapping.Detect() == null, "preserve a frame with obscured slide boundaries");

        var clipped = new Frame(1440, 620, (30, 30, 32));
        clipped.DrawSlide(wideSlide with { X = 0 });
        check(clipped.Detect() == null, "preserve a frame when a slide touches the capture edge");

        var document = new Frame(1100, 700, (30, 30, 32));
        document.DrawSlide(new(35, 80, 500, 570));
        check(document.Detect() == null, "preserve a shared document with no slide-shaped bounds");

        var blank = new Frame(1440, 620, (30, 30, 32));
        blank.Fill(wideSlide, (255, 255, 255));
        check(blank.Detect() == null, "preserve a frame with only a blank light panel");

        var lowContrast = new Frame(1440, 620, (207, 210, 214));
        lowContrast.DrawSlide(wideSlide);
        check(lowContrast.Detect() == null, "preserve a frame without clear contrast at slide boundaries");

        var ambiguous = new Frame(1000, 1100, (30, 30, 32));
        ambiguous.DrawSlide(new(60, 15, 880, 495));
        ambiguous.DrawSlide(new(60, 590, 880, 495));
        check(ambiguous.Detect() == null, "preserve a frame with two plausible slide rectangles");
    }

    sealed class Frame(int width, int height, (byte R, byte G, byte B) background)
    {
        readonly byte[] pixels = CreatePixels(width, height, background);

        public SlideBounds? Detect() => SlideCrop.Find(pixels, width, height);

        public void DrawSlide(SlideBounds slide)
        {
            Fill(slide, (255, 254, 253));
            Fill(new(slide.X + 24, slide.Y + 24, slide.Width / 2, 24), (23, 87, 152));
            Fill(new(slide.X + 30, slide.Y + slide.Height / 3, slide.Width / 4, slide.Height / 3), (81, 105, 113));
        }

        public void Fill(SlideBounds bounds, (byte R, byte G, byte B) color)
        {
            for (int y = bounds.Y; y < bounds.Y + bounds.Height; y++)
                for (int x = bounds.X; x < bounds.X + bounds.Width; x++)
                    WritePixel(pixels, (y * width + x) * 4, color);
        }

        static byte[] CreatePixels(int width, int height, (byte R, byte G, byte B) color)
        {
            var pixels = new byte[width * height * 4];
            for (int i = 0; i < pixels.Length; i += 4)
                WritePixel(pixels, i, color);
            return pixels;
        }

        static void WritePixel(byte[] pixels, int i, (byte R, byte G, byte B) color)
        {
            pixels[i] = color.B;
            pixels[i + 1] = color.G;
            pixels[i + 2] = color.R;
            pixels[i + 3] = 255;
        }
    }
}
