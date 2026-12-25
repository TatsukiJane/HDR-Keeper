using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace AutoHdr.UI;

/// <summary>
/// Everything in the app that appears, disappears or moves by code goes through here; hover, press and focus are animated inside the Star styles.
/// The kinds of motion and their distances come from docs/motion.md of Star, durations and curves are its resources.
/// Without From a motion goes on from where the element is, so a quick second click turns it around.
/// When animations are off in Windows, only opacity changes.
/// </summary>
public static class Motion
{
    const string Instant = "Star.DurationInstant", Fast = "Star.DurationFast", Medium = "Star.DurationMedium";
    const string Even = "Star.EaseOut", Smooth = "Star.EaseSmooth", Lively = "Star.EasingLively"; // Even and Smooth are the function twins of the key splines
    static readonly TimeSpan StaggerStep = TimeSpan.FromMilliseconds(80);

    enum Kind { Fade, Expand, Toast }

    /// <summary>Replaces Visibility: the element fades in and out.</summary>
    public static readonly DependencyProperty ShownProperty = Register("Shown", Kind.Fade);

    /// <summary>Replaces Visibility for a row: it also grows and shrinks, so the rows below slide.</summary>
    public static readonly DependencyProperty ExpandedProperty = Register("Expanded", Kind.Expand);

    /// <summary>Replaces Visibility for a toast: the Star style brings it in, this takes it away.</summary>
    public static readonly DependencyProperty ToastShownProperty = Register("ToastShown", Kind.Toast);

    /// <summary>Replaces Value of a progress bar: the bar grows to the new value.</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached("Value", typeof(double), typeof(Motion),
        new PropertyMetadata(0.0, (d, e) =>
        {
            var bar = (RangeBase)d;
            double value = (double)e.NewValue;
            bar.BeginAnimation(RangeBase.ValueProperty, Moves && value > bar.Value ? To(value, Medium, Smooth, bar.Value) : null);
            bar.Value = value;
        }));

    // The latest fade of the element: an older one may still report its end
    static readonly DependencyProperty FadeProperty = DependencyProperty.RegisterAttached("Fade", typeof(object), typeof(Motion));

    public static bool GetShown(DependencyObject d) => (bool)d.GetValue(ShownProperty);
    public static void SetShown(DependencyObject d, bool value) => d.SetValue(ShownProperty, value);
    public static bool GetExpanded(DependencyObject d) => (bool)d.GetValue(ExpandedProperty);
    public static void SetExpanded(DependencyObject d, bool value) => d.SetValue(ExpandedProperty, value);
    public static bool GetToastShown(DependencyObject d) => (bool)d.GetValue(ToastShownProperty);
    public static void SetToastShown(DependencyObject d, bool value) => d.SetValue(ToastShownProperty, value);
    public static double GetValue(DependencyObject d) => (double)d.GetValue(ValueProperty);
    public static void SetValue(DependencyObject d, double value) => d.SetValue(ValueProperty, value);

    static bool Moves => SystemParameters.ClientAreaAnimation;

    /// <summary>A new section in the same place.</summary>
    public static void Appear(FrameworkElement element) => element.BeginAnimation(UIElement.OpacityProperty, To(1, Fast, Even, from: 0));

    /// <summary>A dialog leaves, then <paramref name="done"/> is called.</summary>
    public static void Leave(FrameworkElement element, Action done)
    {
        var fade = To(0, Fast, Even);
        fade.Completed += (_, _) => done();
        Move(element, 0, 0.99, Fast, Even);
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>The parts come one after another. For rare moments only.</summary>
    public static void Stagger(Panel panel)
    {
        var delay = TimeSpan.Zero;
        foreach (FrameworkElement part in panel.Children)
        {
            var fade = new DoubleAnimationUsingKeyFrames();
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, TimeSpan.Zero));
            fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, delay));
            fade.KeyFrames.Add(new EasingDoubleKeyFrame((double)part.GetAnimationBaseValue(UIElement.OpacityProperty), delay + Time(Fast).TimeSpan, Ease(Even)));
            part.BeginAnimation(UIElement.OpacityProperty, fade);
            Move(part, 0, 1, Medium, Lively, fromY: 12, delay: delay);
            delay += StaggerStep;
        }
    }

    /// <summary>A new value in the same place: a picture of the old one goes down, the new one comes from above.</summary>
    public static void Replace(FrameworkElement element, Canvas ghosts, Action change)
    {
        if (!element.IsVisible || element.ActualWidth == 0)
        {
            change();
            return;
        }
        Ghost(element, ghosts, y: 4, scale: 1, blur: 4);
        change();
        element.BeginAnimation(UIElement.OpacityProperty, To(1, Fast, Even, from: 0));
        Move(element, 0, 1, Medium, Lively, fromY: -8);
        if (!Moves) return;
        var blur = new BlurEffect { Radius = 0 };
        var focus = To(0, Medium, Even, from: 2);
        focus.Completed += (_, _) => { if (element.Effect == blur) element.Effect = null; }; // even an empty blur softens the text
        element.Effect = blur;
        blur.BeginAnimation(BlurEffect.RadiusProperty, focus);
    }

    /// <summary>
    /// Rows are added or removed: new ones come in, a picture of each of the <paramref name="leaving"/> fades, the rest slide to their new places.
    /// The list itself changes at once.
    /// </summary>
    public static void Rows(DataGrid grid, Canvas ghosts, Action change, IEnumerable<object>? leaving = null)
    {
        if (!grid.IsVisible)
        {
            change();
            return;
        }
        var known = grid.Items.Cast<object>().ToHashSet();
        var before = Realized(grid).ToDictionary(r => r.Item, r => r.TranslatePoint(default, grid).Y); // on the way too: a new move starts from there
        foreach (var item in leaving ?? [])
            if (grid.ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row) Ghost(row, ghosts, y: 0, scale: 0.99, blur: 0);

        change();
        grid.UpdateLayout();
        foreach (var row in Realized(grid))
        {
            Move(row, 0, 1, null, Lively);
            if (!known.Contains(row.Item))
            {
                row.BeginAnimation(UIElement.OpacityProperty, To(1, Fast, Even, from: 0));
                Move(row, 0, 1, Medium, Lively, fromY: -8, fromScale: 0.98);
            }
            else if (before.TryGetValue(row.Item, out double old) && old - row.TranslatePoint(default, grid).Y is var shift && Math.Abs(shift) > 0.5)
                Move(row, 0, 1, Medium, Lively, fromY: shift);
        }
    }

    static List<DataGridRow> Realized(DataGrid grid) =>
        Enumerable.Range(0, grid.Items.Count).Select(grid.ItemContainerGenerator.ContainerFromIndex).OfType<DataGridRow>().ToList();

    static void Toggle(FrameworkElement element, bool show, Kind kind)
    {
        if (!element.IsLoaded || element.Parent is UIElement { IsVisible: false })
        {
            element.ClearValue(FadeProperty);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.BeginAnimation(FrameworkElement.HeightProperty, null);
            element.ClearValue(FrameworkElement.MinHeightProperty);
            element.ClearValue(UIElement.IsHitTestVisibleProperty);
            element.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        bool hidden = element.Visibility != Visibility.Visible;
        double height = hidden ? 0 : element.DesiredSize.Height - element.Margin.Top - element.Margin.Bottom; // ActualHeight stops at the padding
        element.Visibility = Visibility.Visible;
        element.IsHitTestVisible = show; // no clicks on what is leaving

        if (kind == Kind.Toast)
        {
            if (show && hidden) // the style plays the whole entrance
            {
                element.ClearValue(FadeProperty);
                element.BeginAnimation(UIElement.OpacityProperty, null);
                Move(element, 0, 1, null, Even);
                return;
            }
            Move(element, show ? 0 : 8, 1, show ? Medium : Instant, show ? Lively : Even);
        }

        var fade = To(show ? 1 : 0, kind == Kind.Toast && !show ? Instant : Fast, Even, hidden ? 0 : null);
        element.SetValue(FadeProperty, fade);
        bool Latest() => element.GetValue(FadeProperty) == fade;
        fade.Completed += (_, _) =>
        {
            if (!show && Latest()) element.Visibility = Visibility.Collapsed;
        };

        if (kind == Kind.Expand && Moves)
        {
            double target = 0;
            if (show)
            {
                element.BeginAnimation(FrameworkElement.HeightProperty, null);
                element.ClearValue(FrameworkElement.MinHeightProperty);
                double width = (element.Parent as FrameworkElement)?.ActualWidth ?? double.PositiveInfinity;
                element.Measure(new Size(width, double.PositiveInfinity));
                target = element.DesiredSize.Height - element.Margin.Top - element.Margin.Bottom;
            }
            element.MinHeight = 0; // the minimum height of the row would not let it shrink
            element.ClipToBounds = true;
            var size = To(target, show ? Medium : Fast, show ? Smooth : Even, height);
            size.Completed += (_, _) =>
            {
                if (!show || !Latest()) return;
                element.BeginAnimation(FrameworkElement.HeightProperty, null); // back to the natural height: the text may wrap later
                element.ClearValue(FrameworkElement.MinHeightProperty);
            };
            element.BeginAnimation(FrameworkElement.HeightProperty, size);
        }
        element.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>A picture of the element at its current place, fading out over whatever takes that place.</summary>
    static void Ghost(FrameworkElement element, Canvas layer, double y, double scale, double blur)
    {
        var size = new Rect(element.RenderSize);
        if (size.Width == 0 || size.Height == 0) return;
        var dpi = VisualTreeHelper.GetDpi(element);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++) // the element itself would bring its margin and transform into the picture
                context.DrawRectangle(new VisualBrush((Visual)VisualTreeHelper.GetChild(element, i))
                    { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = size }, null, size);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(drawing);

        var image = new Image { Source = bitmap, Stretch = Stretch.None };
        var place = element.TranslatePoint(default, layer);
        Canvas.SetLeft(image, place.X);
        Canvas.SetTop(image, place.Y);
        layer.Children.Add(image);

        var fade = To(0, Fast, Even, element.Opacity);
        fade.Completed += (_, _) => layer.Children.Remove(image);
        Move(image, y, scale, Fast, Even);
        if (blur > 0 && Moves)
        {
            var effect = new BlurEffect { Radius = 0 };
            image.Effect = effect;
            effect.BeginAnimation(BlurEffect.RadiusProperty, To(blur, Fast, Even));
        }
        image.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    /// <summary>Moves and scales around the centre. No duration: puts the element there at once.</summary>
    static void Move(FrameworkElement element, double y, double scale, string? duration, string ease,
        double? fromY = null, double? fromScale = null, TimeSpan delay = default)
    {
        if (element.RenderTransform is not TransformGroup { IsFrozen: false, Children: [ScaleTransform size, TranslateTransform shift] })
        {
            if (duration == null) return; // never moved: already there
            size = new ScaleTransform();
            shift = new TranslateTransform();
            element.RenderTransformOrigin = new Point(0.5, 0.5);
            element.RenderTransform = new TransformGroup { Children = { size, shift } };
        }
        if (duration == null || !Moves)
        {
            foreach (var property in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) size.BeginAnimation(property, null);
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            size.ScaleX = size.ScaleY = 1;
            shift.Y = 0;
            return;
        }

        if (fromY is { } start) shift.Y = start; // holds the place until the delay is over
        var move = To(y, duration, ease, fromY);
        move.BeginTime = delay;
        shift.BeginAnimation(TranslateTransform.YProperty, move);
        var grow = To(scale, duration, ease, fromScale);
        size.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        size.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
    }

    static DependencyProperty Register(string name, Kind kind) => DependencyProperty.RegisterAttached(name, typeof(bool), typeof(Motion),
        new PropertyMetadata(true, (d, e) => Toggle((FrameworkElement)d, (bool)e.NewValue, kind)));

    static Duration Time(string key) => (Duration)Application.Current.FindResource(key);
    static IEasingFunction Ease(string key) => (IEasingFunction)Application.Current.FindResource(key);

    static DoubleAnimation To(double value, string duration, string ease, double? from = null) => new()
    {
        From = from,
        To = value,
        Duration = Time(duration),
        EasingFunction = Ease(ease),
    };
}
