using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using KeyDisplay.Core.Combos;

namespace KeyDisplay.App;

/// <summary>鼠标特效层：点击扩散环（光标物理位）、滚轮方向箭头徽章化呈现。</summary>
public partial class OverlayWindow
{
    private KeyboardMapControl? _mapControl;

    // 1.0.5 性能：鼠标特效 Easing 静态冻结，旧实现每次点击 new 3 个 CubicEase
    private static readonly EasingFunctionBase RippleEaseOut = new CubicEase { EasingMode = EasingMode.EaseOut };
    private static readonly EasingFunctionBase RippleEaseIn = new CubicEase { EasingMode = EasingMode.EaseIn };

    private static Color RippleColor(MouseButton b) => b switch
    {
        MouseButton.Left => Color.FromArgb(0xE6, 0xE8, 0x59, 0x0C),   // 暖橙
        MouseButton.Right => Color.FromArgb(0xE6, 0x0B, 0x72, 0x85), // 青
        MouseButton.Middle => Color.FromArgb(0xE6, 0x5A, 0x62, 0x70),
        _ => Color.FromArgb(0xCC, 0x86, 0x8E, 0x9E),
    };

    public void ShowClickRipple(int physX, int physY, MouseButton button)
    {
        if (!IsOverlayVisible) return;
        var p = PhysicalToDip(physX, physY);
        double k = ZoomFactor();
        var ring = new Ellipse
        {
            Width = 22 * k,
            Height = 22 * k,
            Stroke = new SolidColorBrush(RippleColor(button)),
            StrokeThickness = 3.2 * k,
            Fill = null,
            Opacity = 0.95,
        };
        Canvas.SetLeft(ring, p.X);
        Canvas.SetTop(ring, p.Y);
        ring.RenderTransformOrigin = new Point(0.5, 0.5);
        ring.RenderTransform = new ScaleTransform(1, 1);
        RippleCanvas.Children.Add(ring);

        var st = (ScaleTransform)ring.RenderTransform;
        var grow = new DoubleAnimation(1, button == MouseButton.Left ? 2.6 : 2.2, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = RippleEaseOut,
        };
        var fade = new DoubleAnimation(0.95, 0, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = RippleEaseIn,
        };
        fade.Completed += (_, _) => RippleCanvas.Children.Remove(ring);
        st.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        st.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, button == MouseButton.Left ? 2.6 : 2.2, TimeSpan.FromMilliseconds(380))
        {
            EasingFunction = RippleEaseOut,
        });
        ring.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    public void ShowWheelTick(int physX, int physY, bool horizontal, int delta)
    {
        if (!IsOverlayVisible) return;
        var p = PhysicalToDip(physX, physY);
        double k = ZoomFactor();
        string glyph = horizontal
            ? (delta > 0 ? "▶" : "◀")
            : (delta > 0 ? "▲" : "▼");
        var arrow = new TextBlock
        {
            Text = glyph,
            FontSize = 21 * k,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xE8, 0x59, 0x0C)),
        };
        Canvas.SetLeft(arrow, p.X + (horizontal ? 0 : 14 * k));
        Canvas.SetTop(arrow, p.Y + (horizontal ? 10 * k : (delta > 0 ? -6 * k : 10 * k)));
        RippleCanvas.Children.Add(arrow);

        var drift = double.IsNaN(p.X) ? 0 : (horizontal ? 0 : (delta > 0 ? -18 * k : 18 * k));
        var anim = new DoubleAnimation(Canvas.GetTop(arrow) + drift, TimeSpan.FromMilliseconds(520))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(560));
        fade.Completed += (_, _) => RippleCanvas.Children.Remove(arrow);
        arrow.BeginAnimation(Canvas.TopProperty, anim);
        arrow.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private void ClearRipples() => RippleCanvas.Children.Clear();

    // ── 键盘视图接线 ──

    private void EnsureMapControl()
    {
        if (_mapControl is null)
        {
            _mapControl = new KeyboardMapControl();
            MapHost.Child = _mapControl;
        }
        _mapControl.Configure(_appearance, _behavior);
    }

    public void MapSetKey(int vk, bool down) => _mapControl?.SetKeyState(vk, down);

    public void MapReset() => _mapControl?.ResetAll();

    private void MapClearHighlight() => _mapControl?.ResetAll();
}
