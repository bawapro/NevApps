using CoreAnimation;
using Foundation;
using UIKit;

namespace NevApps;

public partial class MainPage
{
    private const string StartupAnimationKey = "nevapps.startup";

    partial void StartPlatformStartupAnimation()
    {
        foreach (var element in StartupAnimatedElements())
            element.HandlerChanged += OnStartupAnimationHandlerChanged;
        ApplyStartupLayerAnimations();
    }

    private VisualElement[] StartupAnimatedElements() =>
        new VisualElement[] { startupRing, startupLogo, startupDot1, startupDot2, startupDot3 };

    private void OnStartupAnimationHandlerChanged(object? sender, EventArgs e)
    {
        if (startupAnimationStarted && !startupFinished)
            ApplyStartupLayerAnimations();
    }

    private void ApplyStartupLayerAnimations()
    {
        // Core Animation runs in the compositor, independently of Blazor's UI-thread work.
        if (startupRing.Handler?.PlatformView is UIView ring && ring.Layer.AnimationForKey(StartupAnimationKey) is null)
        {
            using var rotation = CABasicAnimation.FromKeyPath("transform.rotation.z");
            rotation.From = NSNumber.FromDouble(0);
            rotation.To = NSNumber.FromDouble(Math.PI * 2);
            rotation.Duration = 0.9;
            rotation.RepeatCount = float.PositiveInfinity;
            rotation.TimingFunction = CAMediaTimingFunction.FromName(CAMediaTimingFunction.Linear);
            ring.Layer.AddAnimation(rotation, StartupAnimationKey);
        }
        if (startupLogo.Handler?.PlatformView is UIView logo && logo.Layer.AnimationForKey(StartupAnimationKey) is null)
        {
            using var breathing = CAKeyFrameAnimation.FromKeyPath("transform.scale");
            breathing.Values = new NSObject[] { NSNumber.FromDouble(1), NSNumber.FromDouble(1.04), NSNumber.FromDouble(1) };
            breathing.KeyTimes = new[] { NSNumber.FromDouble(0), NSNumber.FromDouble(0.5), NSNumber.FromDouble(1) };
            breathing.TimingFunctions = new[]
            {
                CAMediaTimingFunction.FromControlPoints(0.42f, 0, 0.58f, 1),
                CAMediaTimingFunction.FromControlPoints(0.42f, 0, 0.58f, 1)
            };
            breathing.Duration = 2.4;
            breathing.RepeatCount = float.PositiveInfinity;
            logo.Layer.AddAnimation(breathing, StartupAnimationKey);
        }
        var dots = new[] { startupDot1, startupDot2, startupDot3 };
        for (var i = 0; i < dots.Length; i++)
        {
            if (dots[i].Handler?.PlatformView is not UIView dot || dot.Layer.AnimationForKey(StartupAnimationKey) is not null)
                continue;
            dot.Layer.Opacity = 0.25f;
            using var pulse = CAKeyFrameAnimation.FromKeyPath("opacity");
            pulse.Values = new NSObject[]
            {
                NSNumber.FromDouble(0.25), NSNumber.FromDouble(1), NSNumber.FromDouble(0.25), NSNumber.FromDouble(0.25)
            };
            pulse.KeyTimes = new[]
            {
                NSNumber.FromDouble(0), NSNumber.FromDouble(0.4), NSNumber.FromDouble(0.8), NSNumber.FromDouble(1)
            };
            pulse.TimingFunctions = Enumerable.Range(0, 3)
                .Select(_ => CAMediaTimingFunction.FromControlPoints(0.25f, 0.1f, 0.25f, 1)).ToArray();
            pulse.BeginTime = CAAnimation.CurrentMediaTime() + i * 0.2;
            pulse.Duration = 1.2;
            pulse.RepeatCount = float.PositiveInfinity;
            dot.Layer.AddAnimation(pulse, StartupAnimationKey);
        }
    }

    partial void StopPlatformStartupAnimation()
    {
        foreach (var element in StartupAnimatedElements())
        {
            element.HandlerChanged -= OnStartupAnimationHandlerChanged;
            if (element.Handler?.PlatformView is UIView view)
                view.Layer.RemoveAnimation(StartupAnimationKey);
        }
    }
}
