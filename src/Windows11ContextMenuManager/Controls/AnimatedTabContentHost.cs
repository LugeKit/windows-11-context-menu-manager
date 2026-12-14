using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Windows11ContextMenuManager.Controls;

public class AnimatedTabContentHost : Panel
{
    private const double EnterDurationSeconds = 0.24;
    private const double ExitDurationSeconds = 0.16;
    private const double MinTransitionDurationSeconds = 0.08;
    private const double SlideDistance = 24.0;
    private const int ExitingZIndex = 0;
    private const int ActiveZIndex = 1;

    public static readonly StyledProperty<HorizontalAlignment> HorizontalContentAlignmentProperty =
        AvaloniaProperty.Register<AnimatedTabContentHost, HorizontalAlignment>(
            nameof(HorizontalContentAlignment),
            defaultValue: HorizontalAlignment.Stretch);

    public static readonly StyledProperty<VerticalAlignment> VerticalContentAlignmentProperty =
        AvaloniaProperty.Register<AnimatedTabContentHost, VerticalAlignment>(
            nameof(VerticalContentAlignment),
            defaultValue: VerticalAlignment.Stretch);

    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<AnimatedTabContentHost, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    private readonly List<ContentEntry> _exitingEntries = [];
    private ContentEntry? _activeEntry;
    private bool _hasInitialLayout;
    private bool _isFrameRequested;

    public HorizontalAlignment HorizontalContentAlignment
    {
        get => GetValue(HorizontalContentAlignmentProperty);
        set => SetValue(HorizontalContentAlignmentProperty, value);
    }

    public VerticalAlignment VerticalContentAlignment
    {
        get => GetValue(VerticalContentAlignmentProperty);
        set => SetValue(VerticalContentAlignmentProperty, value);
    }

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    public void SetContent(
        object? content,
        IDataTemplate? contentTemplate,
        int direction,
        bool vertical,
        bool animate)
    {
        if (_activeEntry is not null && Equals(_activeEntry.Content, content))
        {
            _activeEntry.Presenter.ContentTemplate = contentTemplate;
            return;
        }

        var now = Stopwatch.GetTimestamp();
        var shouldAnimate = animate && _hasInitialLayout && CanAnimate();

        if (_activeEntry is not null)
        {
            var outgoing = _activeEntry;
            _activeEntry = null;
            BeginExitEntry(outgoing, direction, vertical, shouldAnimate, now);
        }

        if (!shouldAnimate)
            ClearExitingEntries();

        if (content is not null)
            _activeEntry = CreateOrRescueEntry(content, contentTemplate, direction, vertical, shouldAnimate, now);

        UpdateClipToBounds();
        InvalidateMeasure();
        InvalidateArrange();

        if (HasActiveAnimations())
            ScheduleFrame();
    }

    public void UpdateContentTemplate(IDataTemplate? contentTemplate)
    {
        if (_activeEntry is not null)
            _activeEntry.Presenter.ContentTemplate = contentTemplate;
    }

    public void ClearContent()
    {
        ClearExitingEntries();

        if (_activeEntry is not null)
        {
            var active = _activeEntry;
            _activeEntry = null;
            RemoveEntry(active);
        }

        ClipToBounds = false;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == HorizontalContentAlignmentProperty)
        {
            var alignment = change.GetNewValue<HorizontalAlignment>();
            ApplyAlignment(alignment, VerticalContentAlignment);
        }
        else if (change.Property == VerticalContentAlignmentProperty)
        {
            var alignment = change.GetNewValue<VerticalAlignment>();
            ApplyAlignment(HorizontalContentAlignment, alignment);
        }
        else if (change.Property == IsAnimationsEnabledProperty && !change.GetNewValue<bool>())
        {
            FlushAnimations();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _hasInitialLayout = false;
        FlushAnimations();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _hasInitialLayout = false;
        _isFrameRequested = false;
        FlushAnimations();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = default(Size);

        if (_activeEntry is not null)
        {
            _activeEntry.Presenter.Measure(availableSize);
            desired = _activeEntry.Presenter.DesiredSize;
        }

        foreach (var entry in _exitingEntries)
            entry.Presenter.Measure(availableSize);

        return desired;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var now = Stopwatch.GetTimestamp();
        var bounds = new Rect(finalSize);

        if (_activeEntry is not null)
        {
            if (_activeEntry.IsPendingEnter)
            {
                _activeEntry.IsPendingEnter = false;
                StartEnterAnimation(_activeEntry, now);
            }

            _activeEntry.Presenter.Arrange(bounds);
            ApplyEntryVisuals(_activeEntry, now);
        }

        foreach (var entry in _exitingEntries)
        {
            entry.Presenter.Arrange(bounds);
            ApplyEntryVisuals(entry, now);
        }

        _hasInitialLayout = true;
        UpdateClipToBounds();

        if (HasActiveAnimations())
            ScheduleFrame();

        return finalSize;
    }

    private ContentEntry CreateOrRescueEntry(
        object content,
        IDataTemplate? contentTemplate,
        int direction,
        bool vertical,
        bool animate,
        long now)
    {
        var exitingIndex = FindExitingEntryIndex(content);
        if (exitingIndex >= 0)
        {
            var rescued = _exitingEntries[exitingIndex];
            _exitingEntries.RemoveAt(exitingIndex);
            RescueExitingEntry(rescued, contentTemplate, vertical, animate, now);
            return rescued;
        }

        return CreateEntry(content, contentTemplate, direction, vertical, animate);
    }

    private ContentEntry CreateEntry(
        object content,
        IDataTemplate? contentTemplate,
        int direction,
        bool vertical,
        bool animate)
    {
        var translate = new TranslateTransform(0, 0);
        var presenter = new ContentPresenter
        {
            Content = content,
            ContentTemplate = contentTemplate,
            HorizontalContentAlignment = HorizontalContentAlignment,
            VerticalContentAlignment = VerticalContentAlignment,
            RenderTransform = translate,
            ZIndex = ActiveZIndex
        };

        Children.Add(presenter);

        var entry = new ContentEntry(content, presenter, translate)
        {
            IsVertical = vertical
        };

        if (animate)
        {
            entry.IsPendingEnter = true;
            entry.PendingStartOffset = direction * SlideDistance;
            presenter.Opacity = 0.0;
            ApplyOffset(entry, entry.PendingStartOffset);
        }
        else
        {
            SettleActiveEntry(entry);
        }

        return entry;
    }

    private static void RescueExitingEntry(
        ContentEntry entry,
        IDataTemplate? contentTemplate,
        bool vertical,
        bool animate,
        long now)
    {
        entry.IsExiting = false;
        entry.IsPendingEnter = false;
        entry.Presenter.ContentTemplate = contentTemplate;
        entry.Presenter.IsHitTestVisible = true;
        entry.Presenter.Focusable = true;
        entry.Presenter.ZIndex = ActiveZIndex;

        if (!animate)
        {
            SettleActiveEntry(entry);
            return;
        }

        var currentOpacity = entry.GetCurrentOpacity(now);
        var currentOffset = entry.IsVertical == vertical ? entry.GetCurrentOffset(now) : 0.0;
        var duration = Math.Max(MinTransitionDurationSeconds, EnterDurationSeconds * (1.0 - currentOpacity));

        entry.IsVertical = vertical;
        entry.OpacityAnimation = ScalarAnimation.Start(currentOpacity, 1.0, now, duration);
        entry.OffsetAnimation = ScalarAnimation.Start(currentOffset, 0.0, now, duration);
        ApplyEntryVisuals(entry, now);
    }

    private void BeginExitEntry(
        ContentEntry entry,
        int direction,
        bool vertical,
        bool animate,
        long now)
    {
        if (!animate || entry.IsPendingEnter)
        {
            RemoveEntry(entry);
            return;
        }

        var currentOpacity = entry.GetCurrentOpacity(now);
        var currentOffset = entry.IsVertical == vertical ? entry.GetCurrentOffset(now) : 0.0;
        var duration = Math.Max(MinTransitionDurationSeconds, ExitDurationSeconds * currentOpacity);
        var targetOffset = direction != 0 ? -direction * SlideDistance : 0.0;

        entry.IsExiting = true;
        entry.IsPendingEnter = false;
        entry.IsVertical = vertical;
        entry.Presenter.IsHitTestVisible = false;
        entry.Presenter.Focusable = false;
        entry.Presenter.ZIndex = ExitingZIndex;
        entry.OpacityAnimation = ScalarAnimation.Start(currentOpacity, 0.0, now, duration);
        entry.OffsetAnimation = ScalarAnimation.Start(currentOffset, targetOffset, now, duration);

        _exitingEntries.Add(entry);
        ApplyEntryVisuals(entry, now);
    }

    private static void StartEnterAnimation(ContentEntry entry, long now)
    {
        entry.OpacityAnimation = ScalarAnimation.Start(0.0, 1.0, now, EnterDurationSeconds);
        entry.OffsetAnimation = Math.Abs(entry.PendingStartOffset) > 0.01
            ? ScalarAnimation.Start(entry.PendingStartOffset, 0.0, now, EnterDurationSeconds)
            : default;
        entry.PendingStartOffset = 0.0;
    }

    private static void SettleActiveEntry(ContentEntry entry)
    {
        entry.IsExiting = false;
        entry.IsPendingEnter = false;
        entry.PendingStartOffset = 0.0;
        entry.OpacityAnimation = default;
        entry.OffsetAnimation = default;
        entry.Presenter.Opacity = 1.0;
        entry.Presenter.IsHitTestVisible = true;
        entry.Presenter.Focusable = true;
        entry.Presenter.ZIndex = ActiveZIndex;
        entry.TranslateTransform.X = 0.0;
        entry.TranslateTransform.Y = 0.0;
    }

    private void ApplyAlignment(HorizontalAlignment horizontal, VerticalAlignment vertical)
    {
        if (_activeEntry is not null)
        {
            _activeEntry.Presenter.HorizontalContentAlignment = horizontal;
            _activeEntry.Presenter.VerticalContentAlignment = vertical;
        }

        foreach (var entry in _exitingEntries)
        {
            entry.Presenter.HorizontalContentAlignment = horizontal;
            entry.Presenter.VerticalContentAlignment = vertical;
        }
    }

    private void RemoveEntry(ContentEntry entry)
    {
        // Clear Content while the presenter is still attached to the logical tree so
        // TabItem-owned content controls are removed from Presenter.LogicalChildren
        // before the presenter itself detaches (otherwise OnDetachedFromLogicalTreeCore
        // cascades into the tab content and permanently clears its logical root).
        entry.Presenter.Content = null;
        entry.Presenter.ContentTemplate = null;
        Children.Remove(entry.Presenter);
    }

    private void ClearExitingEntries()
    {
        foreach (var entry in _exitingEntries)
            RemoveEntry(entry);

        _exitingEntries.Clear();
    }

    private void FlushAnimations()
    {
        ClearExitingEntries();

        if (_activeEntry is not null)
            SettleActiveEntry(_activeEntry);

        ClipToBounds = false;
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

        var now = Stopwatch.GetTimestamp();

        if (_activeEntry is not null)
            ApplyEntryVisuals(_activeEntry, now);

        for (var i = _exitingEntries.Count - 1; i >= 0; i--)
        {
            var entry = _exitingEntries[i];
            ApplyEntryVisuals(entry, now);

            if (!entry.HasActiveAnimation)
            {
                _exitingEntries.RemoveAt(i);
                RemoveEntry(entry);
            }
        }

        UpdateClipToBounds();

        if (HasActiveAnimations())
            ScheduleFrame();
    }

    private static void ApplyEntryVisuals(ContentEntry entry, long now)
    {
        if (entry.OpacityAnimation.IsActive)
        {
            entry.Presenter.Opacity = entry.OpacityAnimation.Evaluate(now);
            if (entry.OpacityAnimation.IsCompleted(now))
            {
                entry.OpacityAnimation = default;
                entry.Presenter.Opacity = entry.IsExiting ? 0.0 : 1.0;
            }
        }

        if (entry.OffsetAnimation.IsActive)
        {
            var offset = entry.OffsetAnimation.Evaluate(now);
            ApplyOffset(entry, offset);

            if (entry.OffsetAnimation.IsCompleted(now))
            {
                entry.OffsetAnimation = default;
                if (!entry.IsExiting)
                {
                    entry.TranslateTransform.X = 0.0;
                    entry.TranslateTransform.Y = 0.0;
                }
            }
        }
        else if (!entry.IsPendingEnter && !entry.IsExiting)
        {
            entry.TranslateTransform.X = 0.0;
            entry.TranslateTransform.Y = 0.0;
        }
    }

    private static void ApplyOffset(ContentEntry entry, double offset)
    {
        if (entry.IsVertical)
        {
            entry.TranslateTransform.X = 0.0;
            entry.TranslateTransform.Y = offset;
        }
        else
        {
            entry.TranslateTransform.X = offset;
            entry.TranslateTransform.Y = 0.0;
        }
    }

    private void UpdateClipToBounds()
    {
        ClipToBounds = HasActiveAnimations();
    }

    private bool HasActiveAnimations()
    {
        if (_exitingEntries.Count > 0)
            return true;

        return _activeEntry is not null && (_activeEntry.HasActiveAnimation || _activeEntry.IsPendingEnter);
    }

    private bool CanAnimate() => IsAnimationsEnabled && IsEffectivelyVisible;

    private int FindExitingEntryIndex(object content)
    {
        for (var i = 0; i < _exitingEntries.Count; i++)
        {
            if (Equals(_exitingEntries[i].Content, content))
                return i;
        }

        return -1;
    }

    private sealed class ContentEntry(object content, ContentPresenter presenter, TranslateTransform translateTransform)
    {
        public object Content { get; } = content;

        public ContentPresenter Presenter { get; } = presenter;

        public TranslateTransform TranslateTransform { get; } = translateTransform;

        public bool IsVertical { get; set; }

        public bool IsExiting { get; set; }

        public bool IsPendingEnter { get; set; }

        public double PendingStartOffset { get; set; }

        public ScalarAnimation OpacityAnimation { get; set; }

        public ScalarAnimation OffsetAnimation { get; set; }

        public bool HasActiveAnimation => OpacityAnimation.IsActive || OffsetAnimation.IsActive;

        public double GetCurrentOpacity(long now) =>
            OpacityAnimation.IsActive ? OpacityAnimation.Evaluate(now) : Presenter.Opacity;

        public double GetCurrentOffset(long now)
        {
            if (OffsetAnimation.IsActive)
                return OffsetAnimation.Evaluate(now);

            return IsVertical ? TranslateTransform.Y : TranslateTransform.X;
        }
    }
}
