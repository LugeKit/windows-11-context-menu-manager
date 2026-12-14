using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;

namespace Windows11ContextMenuManager.Controls;

public class AnimatedExpander : Expander
{
    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<AnimatedExpander, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    private ToggleButton? _header;
    private Border? _contentBorder;
    private CollapsibleContainer? _collapsible;

    protected override Type StyleKeyOverride => typeof(Expander);

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachTemplateParts();
        base.OnApplyTemplate(e);

        _header = e.NameScope.Find<ToggleButton>("ExpanderHeader");
        _contentBorder = e.NameScope.Find<Border>("ExpanderContent");
        _collapsible = e.NameScope.Find<CollapsibleContainer>("PART_Collapsible");

        if (_collapsible is not null)
        {
            _collapsible.IsAnimationsEnabled = IsAnimationsEnabled;
            _collapsible.SlideTarget = e.NameScope.Find<ContentPresenter>("PART_ContentPresenter");
            _collapsible.PropertyChanged += OnCollapsiblePropertyChanged;
        }

        UpdateCornerRadii();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsAnimationsEnabledProperty)
        {
            if (_collapsible is not null)
                _collapsible.IsAnimationsEnabled = change.GetNewValue<bool>();
        }
        else if (change.Property == CornerRadiusProperty)
        {
            UpdateCornerRadii();
        }
    }

    private void OnCollapsiblePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == CollapsibleContainer.IsContentOpenProperty)
            UpdateCornerRadii();
    }

    private void UpdateCornerRadii()
    {
        var radius = CornerRadius;
        var isContentOpen = _collapsible?.IsContentOpen ?? IsExpanded;

        if (_header is not null)
        {
            _header.CornerRadius = isContentOpen
                ? new CornerRadius(radius.TopLeft, radius.TopRight, 0, 0)
                : radius;
        }

        if (_contentBorder is not null)
        {
            _contentBorder.CornerRadius = new CornerRadius(0, 0, radius.BottomRight, radius.BottomLeft);
        }
    }

    private void DetachTemplateParts()
    {
        if (_collapsible is not null)
        {
            _collapsible.PropertyChanged -= OnCollapsiblePropertyChanged;
            _collapsible.SlideTarget = null;
            _collapsible = null;
        }

        _header = null;
        _contentBorder = null;
    }
}
