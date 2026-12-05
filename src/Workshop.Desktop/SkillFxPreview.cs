using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Workshop.Core;

namespace Workshop.Desktop;

/// <summary>按迷宫绘制规则播放一次，结束后显示静态样张。游戏坐标的 Y 轴向上。</summary>
public sealed class SkillFxPreview : FrameworkElement
{
    private SkillFx? current;
    private static readonly DependencyProperty Progress = DependencyProperty.Register("Progress", typeof(double),
        typeof(SkillFxPreview), new FrameworkPropertyMetadata(0.35, FrameworkPropertyMetadataOptions.AffectsRender));

    public void Show(SkillFx? fx)
    {
        fx?.Validate();
        current = fx;
        BeginAnimation(Progress, fx == null ? null :
            new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(fx.Duration)) { FillBehavior = FillBehavior.Stop });
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (current is not { } fx) return;
        double t = (double)GetValue(Progress), scale = Math.Min(ActualWidth, ActualHeight) / 320;
        var color = new SolidColorBrush(Color.FromRgb((byte)fx.R, (byte)fx.G, (byte)fx.B)) { Opacity = 1 - t };
        var pen = new Pen(color, fx.Pattern == "ring" ? 2 : 6 - 4 * t)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        dc.PushTransform(new MatrixTransform(scale, 0, 0, -scale, ActualWidth / 2, ActualHeight / 2));
        for (int i = 0; i < fx.Count; i++)
        {
            switch (fx.Pattern)
            {
                case "ring":
                    double radius = 18 + 72 * t + 5 * i;
                    dc.DrawEllipse(null, pen, new Point(), radius, radius);
                    break;
                case "slash":
                    double x = t * 93 - 100, shift = (2 * i - fx.Count + 1) * 5;
                    dc.DrawLine(pen, new Point(x + shift, x), new Point(x + shift + 100, x + 100));
                    break;
                case "burst":
                    double angle = i * 2 * Math.PI / fx.Count, r = 12 + t * 86;
                    var direction = new Vector(Math.Cos(angle), Math.Sin(angle));
                    dc.DrawLine(pen, (Point)(direction * r), (Point)(direction * (r + 28)));
                    break;
            }
        }
        dc.Pop();
    }
}
