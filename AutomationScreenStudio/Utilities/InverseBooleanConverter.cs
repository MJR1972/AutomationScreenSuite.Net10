//------------------------------------------------------------------------------
// File: InverseBooleanConverter.cs
// Responsibility:
//   Inverts boolean bindings for XAML enable/visibility scenarios.
//------------------------------------------------------------------------------

using System.Globalization;
using System.Windows.Data;

namespace AutomationScreenStudio.Utilities;

/// <summary>
/// Converts a boolean value to its inverse for one-way or two-way binding usage.
/// </summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool flag ? !flag : Binding.DoNothing;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is bool flag ? !flag : Binding.DoNothing;
}
