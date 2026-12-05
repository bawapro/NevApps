using Android.Graphics;
using Android.Views;
using Canvas = Android.Graphics.Canvas;
using Paint = Android.Graphics.Paint;
using RectF = Android.Graphics.RectF;
using AColor = Android.Graphics.Color;

namespace NevApps;

public partial class MainPage
{
    private StartupSurface? startupSurface;

    partial void StartPlatformStartupAnimation()
    {
        if (startupOverlay.Handler?.PlatformView is not ViewGroup host)
            return;
        startupSurface ??= new StartupSurface(host.Context!, Application.Current?.RequestedTheme == AppTheme.Dark);
        if (startupSurface.Parent is null)
        {
            host.AddView(startupSurface, new ViewGroup.LayoutParams(-1, -1));
            host.LayoutChange += OnStartupHostLayoutChanged;
        }
        startupSurface.Layout(0, 0, host.Width, host.Height);
        startupSurface.Start();
    }

    private void OnStartupHostLayoutChanged(object? sender, Android.Views.View.LayoutChangeEventArgs e)
    {
        if (sender is ViewGroup host && startupSurface is not null)
            startupSurface.Layout(0, 0, host.Width, host.Height);
    }

    partial void StopPlatformStartupAnimation()
    {
        if (startupSurface is null)
            return;
        startupSurface.Stop();
        if (startupSurface.Parent is ViewGroup host)
        {
            host.LayoutChange -= OnStartupHostLayoutChanged;
            host.RemoveView(startupSurface);
        }
    }

    /// <summary>
    ///     Renders on its own surface and worker, so WebView work on the UI thread cannot freeze the animation.
    /// </summary>
    private sealed class StartupSurface : SurfaceView, ISurfaceHolderCallback
    {
        private readonly bool dark;
        private CancellationTokenSource? animation;

        public StartupSurface(Android.Content.Context context, bool dark) : base(context)
        {
            this.dark = dark;
            SetZOrderOnTop(true);
            Holder!.SetFormat(Format.Rgba8888);
            Holder!.AddCallback(this);
        }

        public void SurfaceCreated(ISurfaceHolder holder) => Start();
        public void SurfaceChanged(ISurfaceHolder holder, Format format, int width, int height) { }
        public void SurfaceDestroyed(ISurfaceHolder holder) => Stop();

        public void Start()
        {
            if (animation is not null || Holder?.Surface?.IsValid != true)
                return;
            animation = new CancellationTokenSource();
            _ = RenderAsync(animation.Token);
        }

        public void Stop()
        {
            var previous = animation;
            animation = null;
            previous?.Cancel();
        }

        private Task RenderAsync(CancellationToken cancellationToken) => Task.Run(async () =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var density = Resources!.DisplayMetrics!.Density;
            var logoId = Resources.GetIdentifier("logo", "drawable", Context!.PackageName);
            using var logo = BitmapFactory.DecodeResource(Resources, logoId);
            using var paint = new Paint(PaintFlags.AntiAlias | PaintFlags.FilterBitmap | PaintFlags.Dither);
            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var holder = Holder;
                    if (holder?.Surface?.IsValid != true)
                        break;
                    var canvas = OperatingSystem.IsAndroidVersionAtLeast(26)
                        ? holder.LockHardwareCanvas() : holder.LockCanvas();
                    if (canvas is not null)
                    {
                        try
                        {
                            DrawFrame(canvas, paint, logo, density, clock.Elapsed.TotalSeconds);
                        }
                        finally
                        {
                            holder.UnlockCanvasAndPost(canvas);
                        }
                    }
                    await Task.Delay(16, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
            catch (Java.Lang.IllegalStateException) when (cancellationToken.IsCancellationRequested) { }
            catch (Java.Lang.IllegalArgumentException) when (cancellationToken.IsCancellationRequested) { }
        }, cancellationToken);

        private void DrawFrame(Canvas canvas, Paint paint, Bitmap? logo, float density, double seconds)
        {
            var width = canvas.Width / density;
            var height = canvas.Height / density;
            canvas.Save();
            canvas.Scale(density, density);
            var centerX = width / 2;
            var gradientY = height * 0.38f;
            var radius = MathF.Sqrt(centerX * centerX + (height - gradientY) * (height - gradientY));
            using (var gradient = new RadialGradient(centerX, gradientY, radius,
                       dark ? new[] { unchecked((int)0xFF2A2448), unchecked((int)0xFF16141F), unchecked((int)0xFF121212) }
                           : new[] { unchecked((int)0xFFEFEAFF), unchecked((int)0xFFF7F6FB), unchecked((int)0xFFFFFFFF) },
                       new[] { 0f, dark ? 0.46f : 0.42f, dark ? 0.74f : 0.72f }, Shader.TileMode.Clamp!))
            {
                paint.SetStyle(Paint.Style.Fill);
                paint.Alpha = 255;
                paint.SetShader(gradient);
                canvas.DrawRect(0, 0, width, height, paint);
                paint.SetShader(null);
            }

            const float titleHeight = 25.92f, textHeight = 18.24f;
            var top = (height - (112 + 18 + 4 + titleHeight + 18 + textHeight)) / 2;
            var centerY = top + 56;
            paint.SetStyle(Paint.Style.Stroke);
            paint.StrokeWidth = 3;
            paint.Color = dark ? AColor.Argb(46, 177, 166, 255) : AColor.Argb(41, 89, 74, 226);
            canvas.DrawCircle(centerX, centerY, 54.5f, paint);
            paint.Color = AColor.ParseColor(dark ? "#B1A6FF" : "#594AE2");
            using (var ring = new RectF(centerX - 54.5f, centerY - 54.5f, centerX + 54.5f, centerY + 54.5f))
                canvas.DrawArc(ring, -135 + (float)(seconds / 0.9 * 360 % 360), 90, false, paint);

            paint.SetStyle(Paint.Style.Fill);
            paint.Color = AColor.White;
            if (logo is not null)
            {
                var phase = seconds % 2.4 / 2.4;
                var scale = (float)(1 + 0.04 * CssEase(phase < 0.5 ? phase * 2 : (1 - phase) * 2, 0.42, 0, 0.58, 1));
                canvas.Save();
                canvas.Scale(scale, scale, centerX, centerY);
                using var bounds = new RectF(centerX - 36, centerY - 36, centerX + 36, centerY + 36);
                using var clip = new Android.Graphics.Path();
                clip.AddRoundRect(bounds, 18, 18, Android.Graphics.Path.Direction.Cw!);
                canvas.ClipPath(clip);
                canvas.DrawBitmap(logo, null, bounds, paint);
                canvas.Restore();
            }

            paint.TextSize = 21.6f;
            using var titleFont = OperatingSystem.IsAndroidVersionAtLeast(28)
                ? Typeface.Create(Typeface.SansSerif!, 650, false)
                : Typeface.Create("sans-serif", TypefaceStyle.Bold);
            paint.SetTypeface(titleFont);
            paint.Color = AColor.ParseColor(dark ? "#F3F0FF" : "#2A2440");
            DrawSpacedText(canvas, paint, "NevApps", centerX, top + 134, titleHeight, 0.4f);

            paint.TextSize = 15.2f;
            using var bodyFont = Typeface.Create("sans-serif-medium", TypefaceStyle.Normal);
            paint.SetTypeface(bodyFont);
            paint.Color = AColor.ParseColor(dark ? "#BDB7CC" : "#6B657A");
            const string text = "Initializing components";
            var textWidth = paint.MeasureText(text) + (text.Length - 1) * 0.2f;
            var x = (width - textWidth - 15.2f * 1.15f) / 2;
            var textTop = top + 134 + titleHeight + 18;
            DrawSpacedText(canvas, paint, text, x + textWidth / 2, textTop, textHeight, 0.2f);
            var baseline = Baseline(paint, textTop, textHeight);
            x += textWidth + 0.2f;
            for (var i = 0; i < 3; i++)
            {
                paint.Alpha = (int)(255 * DotOpacity(seconds, i * 0.2));
                canvas.DrawText(".", x, baseline, paint);
                x += paint.MeasureText(".") + 0.2f;
            }
            canvas.Restore();
        }

        private static float Baseline(Paint paint, float top, float height)
        {
            using var metrics = paint.GetFontMetrics()!;
            return top + (height - (metrics.Descent - metrics.Ascent)) / 2 - metrics.Ascent;
        }

        private static void DrawSpacedText(Canvas canvas, Paint paint, string text, float center, float top, float height, float spacing)
        {
            var x = center - (paint.MeasureText(text) + (text.Length - 1) * spacing) / 2;
            var baseline = Baseline(paint, top, height);
            foreach (var character in text)
            {
                var letter = character.ToString();
                canvas.DrawText(letter, x, baseline, paint);
                x += paint.MeasureText(letter) + spacing;
            }
        }
    }
}
