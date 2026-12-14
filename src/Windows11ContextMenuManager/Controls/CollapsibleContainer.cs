using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Windows11ContextMenuManager.Controls;

public class CollapsibleContainer : Decorator
{
    private const double ExpandDurationSeconds = 0.24;
    private const double CollapseDurationSeconds = 0.20;
    private const double MinReverseDurationSeconds = 0.08;
    private const double MaxSlideOffset = 12.0;
    private const double BorderFadeThreshold = 0.15;
    private const double FactorEpsilon = 0.001;

    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<CollapsibleContainer, bool>(nameof(IsExpanded));

    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<CollapsibleContainer, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    public static readonly DirectProperty<CollapsibleContainer, bool> IsContentOpenProperty =
        AvaloniaProperty.RegisterDirect<CollapsibleContainer, bool>(
            nameof(IsContentOpen),
            o => o.IsContentOpen);

    private ScalarAnimation _openAnimation;
    private double _openFactor;
    private bool _isContentOpen;
    private bool _hasInitialLayout;
    private bool _isFrameRequested;
    private Control? _slideTarget;
    private TranslateTransform? _slideTransform;

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    public bool IsContentOpen
    {
        get => _isContentOpen;
        private set => SetAndRaise(IsContentOpenProperty, ref _isContentOpen, value);
    }

    internal Control? SlideTarget
    {
        get => _slideTarget;
        set
        {
            if (ReferenceEquals(_slideTarget, value))
                return;

            ResetSlideTarget();
            _slideTarget = value;

            if (_slideTarget is not null)
            {
                _slideTransform = new TranslateTransform(0, 0);
                _slideTarget.RenderTransform = _slideTransform;
                ApplyContentVisuals(Child?.DesiredSize.Height ?? 0);
            }
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsExpandedProperty)
        {
            OnIsExpandedChanged(change.GetNewValue<bool>());
        }
        else if (change.Property == IsAnimationsEnabledProperty && !change.GetNewValue<bool>())
        {
            SettleState(IsExpanded);
        }
        else if (change.Property == ChildProperty)
        {
            ApplyChildState();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _hasInitialLayout = false;
        SettleState(IsExpanded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _hasInitialLayout = false;
        _isFrameRequested = false;
        SettleState(IsExpanded);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var child = Child;
        if (child is null || !_isContentOpen)
            return default;

        child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        var desired = child.DesiredSize;

        if (_openAnimation.IsActive)
            _openFactor = _openAnimation.Evaluate(Stopwatch.GetTimestamp());

        return new Size(desired.Width, Math.Max(0, desired.Height * _openFactor));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _hasInitialLayout = true;

        var child = Child;
        if (child is not null && _isContentOpen)
        {
            child.Arrange(new Rect(0, 0, finalSize.Width, finalSize.Height));
            ApplyContentVisuals(child.DesiredSize.Height);
        }

        return finalSize;
    }

    private void OnIsExpandedChanged(bool expanded)
    {
        if (!_hasInitialLayout || !CanAnimate())
        {
            SettleState(expanded);
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var current = _openAnimation.IsActive ? _openAnimation.Evaluate(now) : _openFactor;
        var target = expanded ? 1.0 : 0.0;
        var distance = Math.Abs(target - current);

        if (distance <= FactorEpsilon)
        {
            SettleState(expanded);
            return;
        }

        var baseDuration = expanded ? ExpandDurationSeconds : CollapseDurationSeconds;
        var duration = Math.Max(MinReverseDurationSeconds, baseDuration * distance);

        _openAnimation = ScalarAnimation.Start(current, target, now, duration);
        _openFactor = current;
        IsContentOpen = true;

        ApplyChildState();
        ApplyContentVisuals(Child?.DesiredSize.Height ?? 0);
        InvalidateMeasure();
        InvalidateArrange();
        ScheduleFrame();
    }

    private void SettleState(bool expanded)
    {
        _openAnimation = default;
        _openFactor = expanded ? 1.0 : 0.0;
        IsContentOpen = expanded;

        ApplyChildState();
        ApplyContentVisuals(Child?.DesiredSize.Height ?? 0);
        InvalidateMeasure();
        InvalidateArrange();
    }

    private void ApplyChildState()
    {
        if (Child is null)
            return;

        Child.IsVisible = _isContentOpen;
        Child.IsHitTestVisible = IsExpanded;
    }

    private void ApplyContentVisuals(double contentHeight)
    {
        var isAnimating = _openAnimation.IsActive;
        ClipToBounds = isAnimating;

        if (Child is Border border)
            border.ClipToBounds = isAnimating;

        if (_slideTarget is not null && _slideTransform is not null)
        {
            if (isAnimating)
            {
                var slideDistance = Math.Min(MaxSlideOffset, contentHeight * 0.2);
                _slideTransform.Y = -slideDistance * (1.0 - _openFactor);
                _slideTarget.Opacity = _openFactor;
            }
            else
            {
                _slideTransform.Y = 0;
                _slideTarget.Opacity = 1.0;
            }

            if (Child is not null)
            {
                Child.Opacity = isAnimating && _openFactor < BorderFadeThreshold
                    ? Math.Clamp(_openFactor / BorderFadeThreshold, 0.0, 1.0)
                    : 1.0;
            }
        }
        else if (Child is not null)
        {
            Child.Opacity = isAnimating ? _openFactor : 1.0;
        }
    }

    private void ResetSlideTarget()
    {
        if (_slideTarget is not null)
        {
            _slideTarget.Opacity = 1.0;
            _slideTarget.RenderTransform = null;
            _slideTarget = null;
        }

        _slideTransform = null;
    }

    private void ScheduleFrame()
    {
        if (_isFrameRequested)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            SettleState(IsExpanded);
            return;
        }

        _isFrameRequested = true;
        topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan _)
    {
        _isFrameRequested = false;

        if (VisualRoot is null || !IsEffectivelyVisible)
        {
            SettleState(IsExpanded);
            return;
        }

        if (!_openAnimation.IsActive)
            return;

        var now = Stopwatch.GetTimestamp();
        _openFactor = _openAnimation.Evaluate(now);

        if (_openAnimation.IsCompleted(now))
        {
            SettleState(IsExpanded);
            return;
        }

        ApplyContentVisuals(Child?.DesiredSize.Height ?? 0);
        InvalidateMeasure();
        InvalidateArrange();
        ScheduleFrame();
    }

    private bool CanAnimate() => IsAnimationsEnabled && IsEffectivelyVisible;
}
