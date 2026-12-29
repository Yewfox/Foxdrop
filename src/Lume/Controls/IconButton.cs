using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Lume.Controls;

/// <summary>A vector-icon button. Appearance and motion live in Themes/Controls.xaml.</summary>
public sealed class IconButton : Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(IconButton), new PropertyMetadata(null));

    public static readonly DependencyProperty IsIconFilledProperty =
        DependencyProperty.Register(nameof(IsIconFilled), typeof(bool), typeof(IconButton), new PropertyMetadata(false));

    public static readonly DependencyProperty IsLightInkProperty =
        DependencyProperty.Register(nameof(IsLightInk), typeof(bool), typeof(IconButton), new PropertyMetadata(false));

    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public bool IsIconFilled
    {
        get => (bool)GetValue(IsIconFilledProperty);
        set => SetValue(IsIconFilledProperty, value);
    }

    /// <summary>True when the glass is in its bright "clear" look and controls should use ink on white glass.</summary>
    public bool IsLightInk
    {
        get => (bool)GetValue(IsLightInkProperty);
        set => SetValue(IsLightInkProperty, value);
    }
}
