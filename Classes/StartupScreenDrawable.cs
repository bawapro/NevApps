namespace NevApps.Classes;

/// <summary>Draws the original CSS radial background in native device-independent units.</summary>
internal sealed class StartupBackgroundDrawable : IDrawable
{
    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        var colors = dark
            ? new[] { Color.FromArgb("#2A2448"), Color.FromArgb("#16141F"), Color.FromArgb("#121212") }
            : new[] { Color.FromArgb("#EFEAFF"), Color.FromArgb("#F7F6FB"), Colors.White };
        var middleStop = dark ? 0.46f : 0.42f;
        var lastStop = dark ? 0.74f : 0.72f;
        var centerX = dirtyRect.Width * 0.5f;
        var centerY = dirtyRect.Height * 0.38f;
        var radius = MathF.Sqrt(centerX * centerX + MathF.Pow(dirtyRect.Height - centerY, 2));
        canvas.FillColor = colors[2];
        canvas.FillRectangle(dirtyRect);
        // Concentric circles keep the gradient circular, matching CSS even on tall screens.
        for (var r = radius * lastStop; r > 0; r -= 1)
        {
            var stop = r / radius;
            var firstHalf = stop < middleStop;
            var from = colors[firstHalf ? 0 : 1];
            var to = colors[firstHalf ? 1 : 2];
            var amount = firstHalf ? stop / middleStop : (stop - middleStop) / (lastStop - middleStop);
            canvas.FillColor = new Color(
                from.Red + (to.Red - from.Red) * amount,
                from.Green + (to.Green - from.Green) * amount,
                from.Blue + (to.Blue - from.Blue) * amount);
            canvas.FillCircle(centerX, centerY, r);
        }
    }
}

/// <summary>Draws the 112-unit, three-unit-wide rotating loading ring.</summary>
internal sealed class StartupRingDrawable : IDrawable
{
    public float Rotation { get; set; }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        canvas.StrokeSize = 3;
        canvas.StrokeColor = Color.FromArgb(dark ? "#2EB1A6FF" : "#29594AE2");
        canvas.DrawCircle(56, 56, 54.5f);
        canvas.SaveState();
        canvas.Rotate(Rotation, 56, 56);
        canvas.StrokeColor = Color.FromArgb(dark ? "#B1A6FF" : "#594AE2");
        canvas.DrawArc(1.5f, 1.5f, 109, 109, 45, 135, false, false);
        canvas.RestoreState();
    }
}
