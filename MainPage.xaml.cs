using Microsoft.AspNetCore.Components.WebView;
using Microsoft.AspNetCore.Components.WebView.Maui;
using NevApps.Classes;

namespace NevApps;

public partial class MainPage : ContentPage
{
    private readonly StartupRingDrawable ringDrawable = new();
#if !ANDROID && !IOS
    private readonly System.Diagnostics.Stopwatch startupClock = new();
    private IDispatcherTimer? startupTimer;
    private AppTheme startupTheme;
#endif
    private bool startupFinished;
    private BlazorWebView? blazorWebView;
    private bool startupAnimationStarted;

    public MainPage()
    {
        InitializeComponent();
        startupBackground.Drawable = new StartupBackgroundDrawable();
#if !ANDROID && !IOS
        startupTheme = Application.Current?.RequestedTheme ?? AppTheme.Light;
#endif
        startupRing.Drawable = ringDrawable;
#if IOS
        // Let the WebView draw into the home-indicator inset so the back
        // strip can fill the curved bottom. Top/sides still avoid the notch.
        SafeAreaEdges = new SafeAreaEdges(
            SafeAreaRegions.Container,
            SafeAreaRegions.Container,
            SafeAreaRegions.Container,
            SafeAreaRegions.None);
#endif
        startupOverlay.HandlerChanged += OnStartupHandlerChanged;
        startupOverlay.Loaded += OnStartupLoaded;
    }

    private void OnStartupHandlerChanged(object? sender, EventArgs e)
    {
        if (startupOverlay.Handler is null)
            StopStartupAnimation();
        else
            StartStartupAnimation();
    }

    private void OnStartupLoaded(object? sender, EventArgs e)
    {
        StartStartupAnimation();
        // Give the native surface its first frame before constructing the WebView.
        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(16), InitializeBlazorWebView);
    }

    private void InitializeBlazorWebView()
    {
        if (blazorWebView is not null || Handler is null)
            return;
        blazorWebView = new BlazorWebView
        {
            HostPage = "wwwroot/index.html",
            BackgroundColor = Application.Current?.RequestedTheme == AppTheme.Dark
                ? Color.FromArgb("#121212") : Colors.White
        };
        blazorWebView.SetAppThemeColor(VisualElement.BackgroundColorProperty, Colors.White, Color.FromArgb("#121212"));
        blazorWebView.RootComponents.Add(new RootComponent
        {
            Selector = "#app",
            ComponentType = typeof(Components.Routes)
        });
        blazorWebView.BlazorWebViewInitialized += OnBlazorWebViewInitialized;
        pageRoot.Children.Insert(0, blazorWebView);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        StartStartupAnimation();
    }

    private void StartStartupAnimation()
    {
        if (startupFinished || startupAnimationStarted || startupOverlay.Handler is null)
            return;
        startupAnimationStarted = true;
#if ANDROID || IOS
        StartPlatformStartupAnimation();
#else
        startupClock.Start();
        startupTimer ??= Dispatcher.CreateTimer();
        startupTimer.Interval = TimeSpan.FromMilliseconds(16);
        startupTimer.Tick -= AnimateStartup;
        startupTimer.Tick += AnimateStartup;
        startupTimer.Start();
#endif
    }

    protected override void OnDisappearing()
    {
        StopStartupAnimation();
        base.OnDisappearing();
    }

    /// <summary>Removes the native loader after Blazor has rendered its first screen.</summary>
    public void HideStartupScreen()
    {
        startupFinished = true;
        StopStartupAnimation();
        startupOverlay.IsVisible = false;
    }

    private void StopStartupAnimation()
    {
        startupAnimationStarted = false;
        StopPlatformStartupAnimation();
#if !ANDROID && !IOS
        startupClock.Stop();
        if (startupTimer is null)
            return;
        startupTimer.Stop();
        startupTimer.Tick -= AnimateStartup;
#endif
    }

    partial void StartPlatformStartupAnimation();
    partial void StopPlatformStartupAnimation();

#if !ANDROID && !IOS
    private void AnimateStartup(object? sender, EventArgs e)
    {
        var seconds = startupClock.Elapsed.TotalSeconds;
        ringDrawable.Rotation = (float)(seconds / 0.9 * 360 % 360);
        startupRing.Invalidate();
        var theme = Application.Current?.RequestedTheme ?? AppTheme.Light;
        if (theme != startupTheme)
        {
            startupTheme = theme;
            startupBackground.Invalidate();
        }
        var phase = seconds % 2.4 / 2.4;
        startupLogo.Scale = 1 + 0.04 * CssEase(phase < 0.5 ? phase * 2 : (1 - phase) * 2, 0.42, 0, 0.58, 1);
        startupDot1.Opacity = DotOpacity(seconds, 0);
        startupDot2.Opacity = DotOpacity(seconds, 0.2);
        startupDot3.Opacity = DotOpacity(seconds, 0.4);
    }
#endif

    private static double DotOpacity(double seconds, double delay)
    {
        if (seconds < delay)
            return 0.25;
        var phase = (seconds - delay) % 1.2 / 1.2;
        if (phase >= 0.8)
            return 0.25;
        var progress = phase < 0.4 ? phase / 0.4 : (0.8 - phase) / 0.4;
        var eased = phase < 0.4 ? CssEase(progress, 0.25, 0.1, 0.25, 1)
            : 1 - CssEase(1 - progress, 0.25, 0.1, 0.25, 1);
        return 0.25 + 0.75 * eased;
    }

    // Match the original CSS cubic-bezier easing rather than MAUI's different cubic curves.
    private static double CssEase(double progress, double x1, double y1, double x2, double y2)
    {
        static double Bezier(double t, double p1, double p2) =>
            3 * (1 - t) * (1 - t) * t * p1 + 3 * (1 - t) * t * t * p2 + t * t * t;
        double low = 0, high = 1;
        for (var i = 0; i < 16; i++)
        {
            var middle = (low + high) / 2;
            if (Bezier(middle, x1, x2) < progress)
                low = middle;
            else
                high = middle;
        }
        return Bezier((low + high) / 2, y1, y2);
    }

    private void OnBlazorWebViewInitialized(object? sender, BlazorWebViewInitializedEventArgs e)
    {
#if ANDROID
            // OxygenOS / Android font scale enlarges rem-based MudBlazor icons and wraps the top nav.
            e.WebView.Settings.TextZoom = 100;
#endif
#if IOS
        // Keep the native WebView available for normal iOS touch/keyboard
        // behavior. The detail and section panes own page scrolling in CSS.
        var scrollView = e.WebView.ScrollView;
        scrollView.ScrollEnabled = true;
        scrollView.ContentInsetAdjustmentBehavior =
            UIKit.UIScrollViewContentInsetAdjustmentBehavior.Never;
#endif
    }
}
