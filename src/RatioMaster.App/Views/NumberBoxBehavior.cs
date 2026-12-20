namespace RatioMaster.Views;

/// <summary>
/// A NumberBox that is emptied (its clear button, or the text deleted) holds NaN. With this on, it falls back
/// to its minimum when it has a positive one, otherwise to 0. App.xaml turns it on for every NumberBox.
/// </summary>
public static class NumberBoxBehavior
{
    public static readonly DependencyProperty ZeroWhenEmptyProperty = DependencyProperty.RegisterAttached(
        "ZeroWhenEmpty", typeof(bool), typeof(NumberBoxBehavior), new PropertyMetadata(false, OnZeroWhenEmptyChanged));

    public static bool GetZeroWhenEmpty(NumberBox box) => (bool)box.GetValue(ZeroWhenEmptyProperty);

    public static void SetZeroWhenEmpty(NumberBox box, bool value) => box.SetValue(ZeroWhenEmptyProperty, value);

    private static void OnZeroWhenEmptyChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not NumberBox box)
        {
            return;
        }

        box.ValueChanged -= OnValueChanged;
        if (args.NewValue is true)
        {
            box.ValueChanged += OnValueChanged;
        }
    }

    private static void OnValueChanged(NumberBox box, NumberBoxValueChangedEventArgs args)
    {
        if (double.IsNaN(args.NewValue))
        {
            box.Value = box.Minimum > 0 ? box.Minimum : 0;
        }
    }
}
