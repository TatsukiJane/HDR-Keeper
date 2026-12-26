using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AutoHdr.UI;

/// <summary>
/// The mascot is a brightness icon with a face. HDR on: long rays, open eyes. HDR off: the rays shrink to dots, the eyes close, the colors fade.
/// In the window it is a whole sun that looks up and to the right, into the window. In the icons it rises from behind a sign with text.
/// A click makes it smile, or open one eye if it sleeps. A series of quick clicks makes it angry.
/// </summary>
public sealed class Mascot : FrameworkElement
{
    const int AngryAfter = 4; // clicks in a row
    static readonly TimeSpan InARow = TimeSpan.FromMilliseconds(600);

    /// <summary>The rays and the eyes: 0 is asleep, 1 is awake. May go a little over 1 in an animation.</summary>
    public static readonly DependencyProperty LightProperty = Register(nameof(Light));
    /// <summary>The colors: 0 is faded, 1 is bright.</summary>
    public static readonly DependencyProperty WarmthProperty = Register(nameof(Warmth));
    /// <summary>The answer to a click, 1 at its peak.</summary>
    public static readonly DependencyProperty PokeProperty = Register(nameof(Poke));
    /// <summary>1 is as angry as it gets.</summary>
    public static readonly DependencyProperty AngerProperty = Register(nameof(Anger));

    public double Light { get => (double)GetValue(LightProperty); set => SetValue(LightProperty, value); }
    public double Warmth { get => (double)GetValue(WarmthProperty); set => SetValue(WarmthProperty, value); }
    public double Poke { get => (double)GetValue(PokeProperty); set => SetValue(PokeProperty, value); }
    public double Anger { get => (double)GetValue(AngerProperty); set => SetValue(AngerProperty, value); }

    /// <summary>The state it is in or goes to. <see cref="Motion.Wake"/> sets it.</summary>
    public bool Awake { get; set; }

    int clicks;
    DateTime lastClick;

    // Asleep, awake and angry: from the lit side to the shaded one
    static readonly Color[] Dim = [Rgb(0xEDE4C8), Rgb(0xDCD1AC), Rgb(0xB4977C), Rgb(0x8F735A)];
    static readonly Color[] Gold = [Rgb(0xFFE88F), Rgb(0xFFD23F), Rgb(0xFF8A1F), Rgb(0xE05A00)];
    static readonly Color[] Rage = [Rgb(0xFFB38A), Rgb(0xFF7A45), Rgb(0xDF3318), Rgb(0xA01508)];
    static readonly Brush Ink = Frozen(new SolidColorBrush(Rgb(0x3F1800)));

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min(ActualWidth, ActualHeight) / 32;
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32)); // clicks between the rays count too
        // In the corner of a card the rays grow away from it: the left and top gaps stay equal and in line with the text
        double middle = HorizontalAlignment == HorizontalAlignment.Left ? End(Dot, Far) : 16;
        var center = new Point(middle, middle);
        // The deep tone: on the yellow status block the light one is lost
        Rays(dc, Frozen(new SolidColorBrush(Tone(2))), center, count: 8, step: 45, first: 0, near: 10.2, Dot, Far, width: 2.6);

        // The light falls on the side the head is turned to, the far side is in shade
        var ball = new RadialGradientBrush
        {
            Center = new Point(0.6, 0.4), GradientOrigin = new Point(0.72, 0.28), RadiusX = 0.72, RadiusY = 0.72,
            GradientStops = [new(Tone(0), 0), new(Tone(1), 0.4), new(Tone(2), 0.78), new(Tone(3), 1)],
        };
        dc.DrawEllipse(Frozen(ball), null, center, 8.2, 8.2);

        // The far eye is narrower: the head is turned. An angry one wakes up even without HDR, a click opens only the near eye
        double open = Math.Max(Open, Anger * 0.9), smile = Poke * Open;
        Eye(dc, center + new Vector(-0.5, -1.9 + 0.7 * Anger), 1.75, 2.9 - 0.8 * Anger, Math.Max(open, Poke * 0.6), smile);
        Eye(dc, center + new Vector(4.7, -2.5 + 0.7 * Anger), 1.45, 2.7 - 0.8 * Anger, open, smile);
        if (Anger > 0)
        {
            dc.PushOpacity(Anger);
            var brow = new Pen(Ink, 1.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(brow, center + new Vector(-3.1, -5.2), center + new Vector(1.3, -3.2));
            dc.DrawLine(brow, center + new Vector(3.3, -3.5), center + new Vector(6.3, -5.4));
            dc.Pop();
        }
        dc.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var now = DateTime.UtcNow;
        clicks = now - lastClick < InARow ? clicks + 1 : 1;
        lastClick = now;
        if (clicks >= AngryAfter) Motion.Anger(this);
        else Motion.Poke(this);
    }

    const double Dot = 12.8, Far = 15.9; // where a ray ends asleep and awake

    /// <summary>The icon for the tray and the taskbar.</summary>
    public static BitmapSource Icon(bool awake, string text, int size)
    {
        var mascot = new Mascot { Light = awake ? 1 : 0, Warmth = awake ? 1 : 0 };
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(size / 32.0, size / 32.0));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, 32, 20)));
            var center = new Point(16, 17.6);
            var fill = mascot.Flat();
            mascot.Rays(dc, fill, center, count: 5, step: 36, first: -72, near: 11.2, dot: 14, far: 16.2, width: 2.8);
            dc.DrawEllipse(fill, null, center, 9, 9);
            mascot.Eye(dc, new Point(13.15, 13.9), 1.8, 2.95, mascot.Open, 0);
            mascot.Eye(dc, new Point(18.85, 13.9), 1.8, 2.95, mascot.Open, 0);
            dc.Pop();

            dc.DrawRoundedRectangle(fill, null, new Rect(0, 18.5, 32, 13.5), 4, 4);
            var label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 13.2, Ink, 1);
            dc.DrawGeometry(Ink, null, label.BuildGeometry(new Point(16 - label.Width / 2, 25.1 - label.Height / 2)));
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return bitmap;
    }

    void Rays(DrawingContext dc, Brush fill, Point center, int count, double step, double first, double near, double dot, double far, double width)
    {
        double end = End(dot, far);
        for (int i = 0; i < count; i++)
        {
            dc.PushTransform(new RotateTransform(first + i * step, center.X, center.Y));
            dc.DrawRoundedRectangle(fill, null, new Rect(center.X - width / 2, center.Y - end, width, end - near), width / 2, width / 2);
            dc.Pop();
        }
    }

    double End(double dot, double far) => dot + (far - dot) * Light;

    // The eyes open after the rays have started to grow
    double Open => Math.Clamp((Light - 0.35) / 0.65, 0, 1);

    // Smiling: the eye narrows to a line, then the line bends up
    void Eye(DrawingContext dc, Point center, double width, double height, double open, double smile)
    {
        if (smile <= 0.5)
        {
            dc.DrawEllipse(Brushes.White, null, center, width, 0.7 + (height - 0.7) * open * (1 - 2 * smile));
            return;
        }
        double bend = (smile - 0.5) * 2 * 1.3;
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(center + new Vector(-width, bend), isFilled: false, isClosed: false);
            path.QuadraticBezierTo(center + new Vector(0, -2 * bend), center + new Vector(width, bend), isStroked: true, isSmoothJoin: true);
        }
        dc.DrawGeometry(null, new Pen(Brushes.White, 1.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
    }

    // Absolute, so that the ball and the sign share one gradient
    Brush Flat() => Frozen(new LinearGradientBrush(Tone(1), Tone(2), new Point(0, 0), new Point(32, 32)) { MappingMode = BrushMappingMode.Absolute });

    Color Tone(int i)
    {
        float warmth = (float)Math.Clamp(Warmth, 0, 1), anger = (float)Math.Clamp(Anger, 0, 1) * 0.85f;
        return (Dim[i] * (1 - warmth) + Gold[i] * warmth) * (1 - anger) + Rage[i] * anger;
    }

    static DependencyProperty Register(string name) => DependencyProperty.Register(name, typeof(double), typeof(Mascot),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    static Color Rgb(int value) => Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
