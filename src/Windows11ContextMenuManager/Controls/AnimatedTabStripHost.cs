using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;

namespace Windows11ContextMenuManager.Controls;

public class AnimatedTabStripHost : Panel
{
    private const double IndicatorDurationSeconds = 0.24;
    private const double MinTransitionDurationSeconds = 0.08;
    private const double RectEpsilon = 0.5;
    private const double DefaultPipeThickness = 2.0;
    private const double PipeEdgeMargin = 2.0;

    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<AnimatedTabStripHost, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    private Border? _indicator;
    private ScalarAnimation _xAnimation;
    private ScalarAnimation _yAnimation;
    private ScalarAnimation _widthAnimation;
    private ScalarAnimation _heightAnimation;
    private Rect _currentRect;
    private Rect _targetRect;
    private bool _hasIndicatorRect;
    private bool _pendingSelectionAnimation;
    private bool _isWaitingForPipeLayout;
    private bool _isFrameRequested;

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    internal Func<Control?>? SelectedTabProvider { get; set; }

    internal Dock TabStripPlacement { get; set; } = Dock.Top;

    internal void SetIndicator(Border? indicator)
    {
        _indicator = indicator;
        if (_indicator is not null)
        {
            _indicator.IsHitTestVisible = false;
            _indicator.IsVisible = false;
        }

        ResetIndicator();
    }

    internal void NotifySelectionChanged(bool animate)
    {
        if (animate && _hasIndicatorRect && CanAnimate())
            _pendingSelectionAnimation = true;
        else
            _pendingSelectionAnimation = false;

        _isWaitingForPipeLayout = false;
        InvalidateArrange();
    }

    internal void ResetIndicator()
    {
        ClearAnimations();
        _hasIndicatorRect = false;
        _pendingSelectionAnimation = false;
        _isWaitingForPipeLayout = false;
        InvalidateArrange();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsAnimationsEnabledProperty && !change.GetNewValue<bool>())
            FlushAnimations();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LayoutUpdated += OnLayoutUpdated;
        ResetIndicator();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LayoutUpdated -= OnLayoutUpdated;
        _isFrameRequested = false;
        ResetIndicator();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var desiredWidth = 0.0;
        var desiredHeight = 0.0;

        foreach (var child in Children)
        {
            child.Measure(availableSize);
            if (ReferenceEquals(child, _indicator))
                continue;

            if (child.DesiredSize.Width > desiredWidth)
                desiredWidth = child.DesiredSize.Width;
            if (child.DesiredSize.Height > desiredHeight)
                desiredHeight = child.DesiredSize.Height;
        }

        return new Size(desiredWidth, desiredHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var fullRect = new Rect(finalSize);
        foreach (var child in Children)
        {
            if (!ReferenceEquals(child, _indicator))
                child.Arrange(fullRect);
        }

        ArrangeIndicator();
        return finalSize;
    }

    private void ArrangeIndicator()
    {
        if (_indicator is null)
            return;

        var selectedTab = SelectedTabProvider?.Invoke();
        if (selectedTab is null)
        {
            HideIndicator();
            return;
        }

        if (!TryResolveIndicatorRect(selectedTab, out var resolvedRect, out var waitingForPipe))
        {
            _isWaitingForPipeLayout = waitingForPipe;
            if (_hasIndicatorRect)
            {
                _indicator.IsVisible = true;
                _indicator.Arrange(_currentRect);
            }
            else
            {
                _indicator.IsVisible = false;
            }

            return;
        }

        _isWaitingForPipeLayout = false;
        var now = Stopwatch.GetTimestamp();
        UpdateIndicatorTarget(resolvedRect, now);
        EvaluateCurrentRect(now);

        _indicator.IsVisible = true;
        _indicator.Arrange(_currentRect);

        if (HasActiveAnimations())
            ScheduleFrame();
    }

    private void UpdateIndicatorTarget(Rect resolvedRect, long now)
    {
        if (!_hasIndicatorRect || !CanAnimate())
        {
            SnapTo(resolvedRect);
            return;
        }

        if (_pendingSelectionAnimation)
        {
            _pendingSelectionAnimation = false;
            StartIndicatorAnimation(resolvedRect, now);
            return;
        }

        if (AreRectsClose(_targetRect, resolvedRect))
            return;

        if (HasActiveAnimations())
            StartIndicatorAnimation(resolvedRect, now);
        else
            SnapTo(resolvedRect);
    }

    private void StartIndicatorAnimation(Rect targetRect, long now)
    {
        var current = EvaluateRectAt(now);
        _targetRect = targetRect;

        if (AreRectsClose(current, targetRect))
        {
            SnapTo(targetRect);
            return;
        }

        var duration = Math.Max(MinTransitionDurationSeconds, IndicatorDurationSeconds);
        _xAnimation = StartAxisAnimation(current.X, targetRect.X, now, duration);
        _yAnimation = StartAxisAnimation(current.Y, targetRect.Y, now, duration);
        _widthAnimation = StartAxisAnimation(current.Width, targetRect.Width, now, duration);
        _heightAnimation = StartAxisAnimation(current.Height, targetRect.Height, now, duration);
        _currentRect = current;
    }

    private static ScalarAnimation StartAxisAnimation(double from, double to, long now, double duration) =>
        Math.Abs(to - from) > RectEpsilon
            ? ScalarAnimation.Start(from, to, now, duration)
            : default;

    private void EvaluateCurrentRect(long now)
    {
        var rect = EvaluateRectAt(now);
        _currentRect = rect;

        if (_xAnimation.IsActive && _xAnimation.IsCompleted(now))
            _xAnimation = default;
        if (_yAnimation.IsActive && _yAnimation.IsCompleted(now))
            _yAnimation = default;
        if (_widthAnimation.IsActive && _widthAnimation.IsCompleted(now))
            _widthAnimation = default;
        if (_heightAnimation.IsActive && _heightAnimation.IsCompleted(now))
            _heightAnimation = default;

        if (!HasActiveAnimations())
            _currentRect = _targetRect;
    }

    private Rect EvaluateRectAt(long now)
    {
        var x = _xAnimation.IsActive ? _xAnimation.Evaluate(now) : _targetRect.X;
        var y = _yAnimation.IsActive ? _yAnimation.Evaluate(now) : _targetRect.Y;
        var width = _widthAnimation.IsActive ? _widthAnimation.Evaluate(now) : _targetRect.Width;
        var height = _heightAnimation.IsActive ? _heightAnimation.Evaluate(now) : _targetRect.Height;
        return new Rect(x, y, Math.Max(0, width), Math.Max(0, height));
    }

    private void SnapTo(Rect rect)
    {
        ClearAnimations();
        _targetRect = rect;
        _currentRect = rect;
        _hasIndicatorRect = true;
        _pendingSelectionAnimation = false;
    }

    private void HideIndicator()
    {
        ClearAnimations();
        _hasIndicatorRect = false;
        _pendingSelectionAnimation = false;
        _isWaitingForPipeLayout = false;

        if (_indicator is not null)
            _indicator.IsVisible = false;
    }

    private void FlushAnimations()
    {
        ClearAnimations();
        _pendingSelectionAnimation = false;

        if (_hasIndicatorRect)
            _currentRect = _targetRect;

        InvalidateArrange();
    }

    private void ClearAnimations()
    {
        _xAnimation = default;
        _yAnimation = default;
        _widthAnimation = default;
        _heightAnimation = default;
    }

    private bool HasActiveAnimations() =>
        _xAnimation.IsActive || _yAnimation.IsActive || _widthAnimation.IsActive || _heightAnimation.IsActive;

    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (!_isWaitingForPipeLayout)
            return;

        var selectedTab = SelectedTabProvider?.Invoke();
        if (selectedTab is null)
        {
            _isWaitingForPipeLayout = false;
            return;
        }

        if (TryResolveIndicatorRect(selectedTab, out _, out var stillWaiting) || !stillWaiting)
        {
            _isWaitingForPipeLayout = false;
            InvalidateArrange();
        }
    }

    private bool TryResolveIndicatorRect(Control tabContainer, out Rect rect, out bool waitingForPipe)
    {
        var pipe = FindSelectedPipe(tabContainer);
        if (pipe is not null)
        {
            if (pipe.IsVisible && pipe.Bounds.Width > 0 && pipe.Bounds.Height > 0)
            {
                var pipeOrigin = pipe.TranslatePoint(default, this);
                if (pipeOrigin.HasValue)
                {
                    rect = new Rect(pipeOrigin.Value, pipe.Bounds.Size);
                    waitingForPipe = false;
                    return true;
                }
            }

            rect = default;
            waitingForPipe = true;
            return false;
        }

        waitingForPipe = false;
        return TryResolveFallbackRect(tabContainer, out rect);
    }

    private bool TryResolveFallbackRect(Control tabContainer, out Rect rect)
    {
        if (tabContainer.Bounds.Width <= 0 || tabContainer.Bounds.Height <= 0)
        {
            rect = default;
            return false;
        }

        var origin = tabContainer.TranslatePoint(default, this);
        if (!origin.HasValue)
        {
            rect = default;
            return false;
        }

        var padding = tabContainer is TabItem tabItem ? tabItem.Padding : default;
        var thickness = ResolvePipeThickness();
        var bounds = tabContainer.Bounds;

        rect = TabStripPlacement switch
        {
            Dock.Bottom => new Rect(
                origin.Value.X + padding.Left,
                origin.Value.Y + PipeEdgeMargin,
                Math.Max(0, bounds.Width - padding.Left - padding.Right),
                thickness),
            Dock.Left => new Rect(
                origin.Value.X + PipeEdgeMargin,
                origin.Value.Y + padding.Top,
                thickness,
                Math.Max(0, bounds.Height - padding.Top - padding.Bottom)),
            Dock.Right => new Rect(
                origin.Value.X + bounds.Width - thickness - PipeEdgeMargin,
                origin.Value.Y + padding.Top,
                thickness,
                Math.Max(0, bounds.Height - padding.Top - padding.Bottom)),
            _ => new Rect(
                origin.Value.X + padding.Left,
                origin.Value.Y + bounds.Height - thickness - PipeEdgeMargin,
                Math.Max(0, bounds.Width - padding.Left - padding.Right),
                thickness)
        };

        return rect.Width > 0 && rect.Height > 0;
    }

    private double ResolvePipeThickness()
    {
        if (this.TryFindResource("TabItemPipeThickness", ActualThemeVariant, out var value)
            && value is double thickness
            && thickness > 0)
        {
            return thickness;
        }

        return DefaultPipeThickness;
    }

    private static Border? FindSelectedPipe(Visual visual)
    {
        foreach (var child in visual.GetVisualChildren())
        {
            if (child is Border { Name: "PART_SelectedPipe" } pipe)
                return pipe;

            if (child is ContentPresenter)
                continue;

            var nested = FindSelectedPipe(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private void ScheduleFrame()
    {
        if (_isFrameRequested)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
        {
            FlushAnimations();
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
            FlushAnimations();
            return;
        }

        if (!HasActiveAnimations())
            return;

        EvaluateCurrentRect(Stopwatch.GetTimestamp());
        InvalidateArrange();

        if (HasActiveAnimations())
            ScheduleFrame();
    }

    private bool CanAnimate() => IsAnimationsEnabled && IsEffectivelyVisible;

    private static bool AreRectsClose(Rect a, Rect b) =>
        Math.Abs(a.X - b.X) <= RectEpsilon
        && Math.Abs(a.Y - b.Y) <= RectEpsilon
        && Math.Abs(a.Width - b.Width) <= RectEpsilon
        && Math.Abs(a.Height - b.Height) <= RectEpsilon;
}
