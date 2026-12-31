using System;
using System.Globalization;
using System.Windows;
using CrmApp.Models;

namespace CrmApp;

public partial class EventEditorWindow : Window
{
    public GrantEvent EventItem { get; }

    public EventEditorWindow(GrantEvent existingEvent)
    {
        InitializeComponent();
        EventItem = existingEvent;
        EventStatusBox.ItemsSource = Enum.GetValues<GrantStatus>();

        EventTitleBox.Text = existingEvent.Title;
        EventStatusBox.SelectedItem = existingEvent.Status;
        EventFollowUpPicker.SelectedDate = existingEvent.FollowUpDate?.ToDateTime(TimeOnly.MinValue);
        EventAppliedDatePicker.SelectedDate = existingEvent.AppliedDate?.ToDateTime(TimeOnly.MinValue);
        EventDeadlinePicker.SelectedDate = existingEvent.ApplicationDeadline?.ToDateTime(TimeOnly.MinValue);
        EventAppliedAmountBox.Text = existingEvent.AppliedAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventGrantedAmountBox.Text = existingEvent.GrantedAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventPaidAmountBox.Text = existingEvent.PaidAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventDraftBox.Text = existingEvent.ApplicationDraft;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        EventItem.Title = EventTitleBox.Text.Trim();
        EventItem.Status = EventStatusBox.SelectedItem is GrantStatus s ? s : GrantStatus.Afventer;
        EventItem.FollowUpDate = EventFollowUpPicker.SelectedDate is DateTime f ? DateOnly.FromDateTime(f) : null;
        EventItem.AppliedDate = EventAppliedDatePicker.SelectedDate is DateTime a ? DateOnly.FromDateTime(a) : null;
        EventItem.ApplicationDeadline = EventDeadlinePicker.SelectedDate is DateTime d ? DateOnly.FromDateTime(d) : null;
        EventItem.AppliedAmount = ParseDecimal(EventAppliedAmountBox.Text);
        EventItem.GrantedAmount = ParseDecimal(EventGrantedAmountBox.Text);
        EventItem.PaidAmount = ParseDecimal(EventPaidAmountBox.Text);
        EventItem.ApplicationDraft = EventDraftBox.Text;

        DialogResult = true;
    }

    private static decimal ParseDecimal(string text)
    {
        var normalized = text.Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }
}