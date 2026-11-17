using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ParSulfiteDashboard.Utils;

namespace ParSulfiteDashboard.Controls;

public partial class PersianDatePicker : UserControl
{
    private const int LastSelectableYear = 1450;
    private static readonly string[] MonthNames =
    {
        "فروردین", "اردیبهشت", "خرداد", "تیر", "مرداد", "شهریور",
        "مهر", "آبان", "آذر", "دی", "بهمن", "اسفند",
    };

    private sealed record NumberOption(int Value)
    {
        public override string ToString() => PersianDigits.ToPersian(Value.ToString());
    }

    private readonly PersianCalendar _calendar = new();
    private DateTime _selectedDate;
    private bool _updating = true;

    public event EventHandler? DateChanged;

    public PersianDatePicker()
    {
        InitializeComponent();
        var year = _calendar.GetYear(DateTime.Today);
        var firstYear = Math.Min(year - 5, LastSelectableYear);
        var lastYear = Math.Max(year, LastSelectableYear);
        YearBox.ItemsSource = Enumerable.Range(firstYear, lastYear - firstYear + 1)
            .Select(value => new NumberOption(value)).ToList();
        MonthBox.ItemsSource = MonthNames;
        SelectedDate = DateTime.Today;
    }

    public DateTime SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (_selectedDate == value.Date) return;

            _updating = true;
            var year = new NumberOption(_calendar.GetYear(value));
            var years = (IEnumerable<NumberOption>)YearBox.ItemsSource;
            if (!years.Contains(year))
                YearBox.ItemsSource = years.Append(year).OrderBy(option => option.Value).ToList();

            YearBox.SelectedItem = year;
            MonthBox.SelectedIndex = _calendar.GetMonth(value) - 1;
            SetDayOptions(_calendar.GetDayOfMonth(value));
            DisplayDate(value.Date);
            _updating = false;
        }
    }

    private void DisplayDate(DateTime date)
    {
        _selectedDate = date;
        DateDisplayText.Text = PersianDate.Format(date);
    }

    private void SetDayOptions(int preferredDay)
    {
        var year = ((NumberOption)YearBox.SelectedItem).Value;
        var month = MonthBox.SelectedIndex + 1;
        var days = _calendar.GetDaysInMonth(year, month);
        DayBox.ItemsSource = Enumerable.Range(1, days).Select(day => new NumberOption(day)).ToList();
        DayBox.SelectedIndex = Math.Min(preferredDay, days) - 1;
    }

    private void YearOrMonth_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_updating || YearBox.SelectedItem is null || MonthBox.SelectedIndex < 0) return;

        _updating = true;
        SetDayOptions(_calendar.GetDayOfMonth(SelectedDate));
        _updating = false;
        ApplySelection();
    }

    private void Day_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating) ApplySelection();
    }

    private void ApplySelection()
    {
        if (DayBox.SelectedItem is not NumberOption day) return;

        var year = ((NumberOption)YearBox.SelectedItem).Value;
        var date = _calendar.ToDateTime(year, MonthBox.SelectedIndex + 1, day.Value, 0, 0, 0, 0);
        if (date == SelectedDate) return;

        DisplayDate(date);
        DateChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EditDateButton_Click(object sender, RoutedEventArgs e)
    {
        var editing = DateEditPanel.Visibility != Visibility.Visible;
        DateEditPanel.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        DateDisplayBorder.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
        EditDateButton.Content = editing ? "✔" : "✏";
        AutomationProperties.SetName(EditDateButton, editing ? "تأیید تاریخ" : "ویرایش تاریخ");
    }
}
