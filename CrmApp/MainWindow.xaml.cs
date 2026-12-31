using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using CrmApp.Data;
using CrmApp.Models;
using CrmApp.Services;
using Microsoft.Win32;
using System.Windows.Media;

namespace CrmApp;

public partial class MainWindow : Window
{
    private readonly DatabaseService _db = new();
    private readonly UpdateChecker _updateChecker = new();
    private readonly List<Organization> _allOrganizations = [];
    private readonly ObservableCollection<Organization> _filteredOrganizations = [];

    private readonly DispatcherTimer _autoSaveTimer = new()
    {
        Interval = TimeSpan.FromMilliseconds(800)
    };

    private Organization? _currentOrg;
    private ContactPerson? _currentContact;
    private GrantEvent? _currentEvent;
    private bool _isBinding;
    private bool _isDirty;

    public sealed record CalendarDateItem(
        DateOnly Date,
        string DateFormatted,
        string DateType,
        string OrganizationName,
        string EventTitle,
        GrantStatus Status);

    public MainWindow()
    {
        InitializeComponent();
        
        OrganizationsList.ItemsSource = _filteredOrganizations;

        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            SaveCurrentOrganizationSilent();
        };

        Closing += (_, _) =>
        {
            _autoSaveTimer.Stop();
            if (_isDirty)
                SaveCurrentOrganizationSilent();
        };

        HookAutoSaveEvents();

        _db.Initialize();
        ReloadOrganizations();
        RefreshCalendar();
    }

    private void HookAutoSaveEvents()
    {
        OrgNameBox.TextChanged += (_, _) => ScheduleAutoSave();
        OrgTypeBox.TextChanged += (_, _) => ScheduleAutoSave();
        OrgAddressBox.TextChanged += (_, _) => ScheduleAutoSave();
        OrgZipBox.TextChanged += (_, _) => ScheduleAutoSave();
        OrgCityBox.TextChanged += (_, _) => ScheduleAutoSave();

        ContactNameBox.TextChanged += (_, _) => ScheduleAutoSave();
        ContactTitleBox.TextChanged += (_, _) => ScheduleAutoSave();
        ContactAddressBox.TextChanged += (_, _) => ScheduleAutoSave();
        ContactZipBox.TextChanged += (_, _) => ScheduleAutoSave();
        ContactCityBox.TextChanged += (_, _) => ScheduleAutoSave();
        ContactNoteBox.TextChanged += (_, _) => ScheduleAutoSave();

        
    }

    private void ReloadOrganizations(long? selectOrgId = null)
    {
        _allOrganizations.Clear();
        _allOrganizations.AddRange(_db.GetAllOrganizations());
        ApplyFilter(selectOrgId);
    }

    private void ApplyFilter(long? selectOrgId = null)
    {
        var q = SearchBox.Text.Trim();
        var matches = string.IsNullOrEmpty(q)
            ? _allOrganizations
            : _allOrganizations.Where(o =>
                o.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                o.PostalCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                o.City.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                o.OrganizationType.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

        _filteredOrganizations.Clear();
        foreach (var org in matches)
            _filteredOrganizations.Add(org);

        if (selectOrgId.HasValue)
            OrganizationsList.SelectedItem = _filteredOrganizations.FirstOrDefault(o => o.Id == selectOrgId.Value);
        else if (_filteredOrganizations.Count > 0)
            OrganizationsList.SelectedIndex = 0;
        else
            SelectOrganization(null);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void OrganizationsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isBinding) return;
        FlushPendingAutoSave();
        SelectOrganization(OrganizationsList.SelectedItem as Organization);
    }

    private void SelectOrganization(Organization? org)
    {
        _isBinding = true;
        _currentOrg = org;

        OrgNameBox.Text = org?.Name ?? string.Empty;
        OrgTypeBox.Text = org?.OrganizationType ?? string.Empty;
        OrgAddressBox.Text = org?.Address ?? string.Empty;
        OrgZipBox.Text = org?.PostalCode ?? string.Empty;
        OrgCityBox.Text = org?.City ?? string.Empty;

        ContactsList.ItemsSource = org?.Contacts;
        ContactsList.SelectedIndex = org?.Contacts.Count > 0 ? 0 : -1;
        SelectContact(ContactsList.SelectedItem as ContactPerson);

        EventsGrid.ItemsSource = org?.Events;
        EventsGrid.SelectedIndex = org?.Events.Count > 0 ? 0 : -1;
        SelectEvent(EventsGrid.SelectedItem as GrantEvent);

        _isBinding = false;
    }

    private void NewOrganization_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingAutoSave();
        var org = new Organization { Name = "Ny organisation" };
        _allOrganizations.Add(org);
        _filteredOrganizations.Add(org);
        OrganizationsList.SelectedItem = org;
        OrgNameBox.Focus();
        OrgNameBox.SelectAll();
        ScheduleAutoSave();
    }

    private void DeleteOrganization_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null) return;
        if (MessageBox.Show($"Slet '{_currentOrg.Name}' og alle tilhørende kontakter/events?",
                "Bekræft sletning", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        _autoSaveTimer.Stop();
        _isDirty = false;

        if (_currentOrg.Id > 0)
            _db.DeleteOrganization(_currentOrg.Id);

        ReloadOrganizations();
        RefreshCalendar();
        StatusText.Text = "Organisation slettet.";
    }

    // --- Kontaktpersoner ---

    private void ContactsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isBinding) return;
        CommitContactEditor();
        SelectContact(ContactsList.SelectedItem as ContactPerson);
        ScheduleAutoSave();
    }

    private void SelectContact(ContactPerson? contact)
    {
        _currentContact = contact;
        ContactNameBox.Text = contact?.Name ?? string.Empty;
        ContactTitleBox.Text = contact?.Title ?? string.Empty;
        ContactAddressBox.Text = contact?.Address ?? string.Empty;
        ContactZipBox.Text = contact?.PostalCode ?? string.Empty;
        ContactCityBox.Text = contact?.City ?? string.Empty;
        ContactNoteBox.Text = contact?.Note ?? string.Empty;

        PhonesList.ItemsSource = contact?.Phones;
        EmailsList.ItemsSource = contact?.Emails;
    }

    private void AddContact_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null) return;
        CommitContactEditor();

        var contact = new ContactPerson { Name = "Ny kontaktperson" };
        _currentOrg.Contacts.Add(contact);
        ContactsList.SelectedItem = contact;
        SelectContact(contact);
        ContactNameBox.Focus();
        ScheduleAutoSave();
    }

    private void DeleteContact_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null || _currentContact is null) return;
        if (_currentContact.Id > 0)
            _db.DeleteContact(_currentContact.Id);

        _currentOrg.Contacts.Remove(_currentContact);
        SelectContact(_currentOrg.Contacts.FirstOrDefault());
        ScheduleAutoSave();
    }

    private void AddPhone_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null) return;
        var phone = NewPhoneBox.Text.Trim();
        if (phone.Length == 0) return;

        _currentContact.Phones.Add(phone);
        NewPhoneBox.Clear();
        ScheduleAutoSave();
    }

    private void RemovePhone_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null || PhonesList.SelectedItem is not string phone) return;
        _currentContact.Phones.Remove(phone);
        ScheduleAutoSave();
    }

    private void AddEmail_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null) return;
        var email = NewEmailBox.Text.Trim();
        if (email.Length == 0) return;

        _currentContact.Emails.Add(email);
        NewEmailBox.Clear();
        ScheduleAutoSave();
    }

    private void RemoveEmail_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null || EmailsList.SelectedItem is not string email) return;
        _currentContact.Emails.Remove(email);
        ScheduleAutoSave();
    }

    // --- Events & Ansøgninger ---

    private void EventsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isBinding) return;
        CommitEventEditor();
        SelectEvent(EventsGrid.SelectedItem as GrantEvent);
        ScheduleAutoSave();
    }

   private void SelectEvent(GrantEvent? ev)
{
    _currentEvent = ev;
}

    private void AddEvent_Click(object sender, RoutedEventArgs e)
{
    if (_currentOrg is null) return;

    var ev = new GrantEvent { Title = "Nyt event / ansøgning" };
    var dialog = new EventEditorWindow(ev) { Owner = this };
    if (dialog.ShowDialog() != true) return;

    _currentOrg.Events.Add(ev);
    EventsGrid.SelectedItem = ev;
    _currentEvent = ev;
    SaveCurrentOrganizationSilent();
}

private void EditEvent_Click(object sender, RoutedEventArgs e)
{
    OpenSelectedEventEditor();
}

private void EventsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
{
    OpenSelectedEventEditor();
}

private void OpenSelectedEventEditor()
{
    if (_currentOrg is null || EventsGrid.SelectedItem is not GrantEvent ev) return;

    var dialog = new EventEditorWindow(ev) { Owner = this };
    if (dialog.ShowDialog() != true) return;

    _currentEvent = ev;
    EventsGrid.Items.Refresh();
    SaveCurrentOrganizationSilent();
}

    private void DeleteEvent_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null || _currentEvent is null) return;
        if (_currentEvent.Id > 0)
            _db.DeleteEvent(_currentEvent.Id);

        _currentOrg.Events.Remove(_currentEvent);
        SelectEvent(_currentOrg.Events.FirstOrDefault());
        ScheduleAutoSave();
    }

    // --- Auto-save, Backup & Restore ---

    private void ScheduleAutoSave()
    {
        if (_isBinding || _currentOrg is null) return;
        _isDirty = true;
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
        StatusText.Text = "Ændringer afventer auto-gem...";
    }

    private void FlushPendingAutoSave()
    {
        _autoSaveTimer.Stop();
        if (_isDirty)
            SaveCurrentOrganizationSilent();
    }

    private void SaveCurrentOrganizationSilent()
    {
        if (_currentOrg is null) return;
        if (string.IsNullOrWhiteSpace(_currentOrg.Name) && string.IsNullOrWhiteSpace(OrgNameBox.Text))
            return;

        try
        {
            CommitCurrentEditorState();

            var orgId = _db.SaveOrganization(_currentOrg);
            _currentOrg.Id = orgId;

            foreach (var contact in _currentOrg.Contacts)
                _db.SaveContact(orgId, contact);
            foreach (var ev in _currentOrg.Events)
                _db.SaveEvent(orgId, ev);

            _isDirty = false;
            RefreshCalendar();
            StatusText.Text = $"Auto-gemt kl. {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Auto-gem fejlede: {ex.Message}";
        }
    }

    private void SaveAll_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingAutoSave();
        if (_currentOrg is null) return;

        var orgId = _currentOrg.Id;
        _isBinding = true;
        ReloadOrganizations(orgId > 0 ? orgId : null);
        _isBinding = false;
        RefreshCalendar();
        StatusText.Text = $"Gemt kl. {DateTime.Now:HH:mm:ss}.";
    }

    private void BackupDatabase_Click(object sender, RoutedEventArgs e)
    {
        FlushPendingAutoSave();
        var dialog = new OpenFolderDialog { Title = "Vælg mappe til database-backup" };
        if (dialog.ShowDialog() != true) return;

        var savedFile = _db.BackupDatabase(dialog.FolderName);
        StatusText.Text = $"Backup gemt: {savedFile}";
        MessageBox.Show($"Backup oprettet:\n{savedFile}", "Backup fuldført", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RestoreDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Vælg SQLite backup-fil til gendannelse",
            Filter = "SQLite database (*.db)|*.db|Alle filer (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true) return;

        var confirm = MessageBox.Show(
            "Nuværende database sikkerhedskopieres først, og derefter overskrives data med den valgte backup.\nVil du fortsætte?",
            "Gendan database",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes) return;

        try
        {
            _autoSaveTimer.Stop();
            _isDirty = false;

            _db.RestoreDatabase(dialog.FileName);
            ReloadOrganizations();
            RefreshCalendar();

            StatusText.Text = $"Database gendannet fra {Path.GetFileName(dialog.FileName)}.";
            MessageBox.Show("Databasen blev gendannet.", "Restore fuldført", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Restore fejlede: {ex.Message}";
            MessageBox.Show($"Kunne ikke gendanne database:\n{ex.Message}", "Fejl", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // --- Kalender ---

    private List<CalendarDateItem> BuildCalendarItems()
    {
        var items = new List<CalendarDateItem>();

        foreach (var org in _allOrganizations)
        {
            foreach (var ev in org.Events)
            {
                AddDate(ev.FollowUpDate, "Opfølgning");
                AddDate(ev.AppliedDate, "Ansøgt");
                AddDate(ev.ApplicationDeadline, "Ansøgningsfrist");

                void AddDate(DateOnly? date, string type)
                {
                    if (!date.HasValue) return;
                    items.Add(new CalendarDateItem(
                        date.Value,
                        date.Value.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture),
                        type,
                        org.Name,
                        ev.Title,
                        ev.Status));
                }
            }
        }

        return items.OrderBy(i => i.Date).ThenBy(i => i.OrganizationName).ToList();
    }

   private DateOnly _calendarMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);

private void PrevMonth_Click(object sender, RoutedEventArgs e)
{
    _calendarMonth = _calendarMonth.AddMonths(-1);
    RefreshCalendar();
}

private void NextMonth_Click(object sender, RoutedEventArgs e)
{
    _calendarMonth = _calendarMonth.AddMonths(1);
    RefreshCalendar();
}

private void TodayMonth_Click(object sender, RoutedEventArgs e)
{
    _calendarMonth = new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);
    RefreshCalendar();
}

private void RefreshCalendar()
{
    if (MonthCalendarGrid is null || CalendarMonthTitle is null)
        return;

    var daCulture = new CultureInfo("da-DK");
    var monthName = _calendarMonth.ToString("MMMM yyyy", daCulture);
    CalendarMonthTitle.Text = char.ToUpper(monthName[0]) + monthName[1..];

    // Saml alle datoer fra ALLE organisationer grupperet pr. dato
    var itemsByDate = _allOrganizations
        .SelectMany(org => org.Events.SelectMany(ev => new[]
        {
            (Date: ev.FollowUpDate, Type: "Opfølgning", Color: "#1565C0", Org: org, Event: ev),
            (Date: ev.AppliedDate, Type: "Ansøgt", Color: "#2E7D32", Org: org, Event: ev),
            (Date: ev.ApplicationDeadline, Type: "Ansøgningsfrist", Color: "#C62828", Org: org, Event: ev)
        }))
        .Where(x => x.Date.HasValue)
        .GroupBy(x => x.Date!.Value)
        .ToDictionary(g => g.Key, g => g.ToList());

    MonthCalendarGrid.Children.Clear();

    // Find mandag i den første uge på kalendervisningen
    var firstDayOfMonth = _calendarMonth;
    int offset = ((int)firstDayOfMonth.DayOfWeek + 6) % 7; // Mandag = 0 .. Søndag = 6
    var startDate = firstDayOfMonth.AddDays(-offset);
    var today = DateOnly.FromDateTime(DateTime.Today);

    for (int i = 0; i < 42; i++)
    {
        var date = startDate.AddDays(i);
        var isCurrentMonth = date.Month == _calendarMonth.Month && date.Year == _calendarMonth.Year;
        var isToday = date == today;

        var cellBorder = new Border
        {
            Background = isToday
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#E8F0FE"))
                : isCurrentMonth
                    ? Brushes.White
                    : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F7F7F7")),
            BorderBrush = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#DDD")),
            BorderThickness = new Thickness(0.5),
            Padding = new Thickness(4)
        };

        var stack = new StackPanel();

        // Dato-nummer
        stack.Children.Add(new TextBlock
        {
            Text = date.Day.ToString(),
            FontWeight = isToday ? FontWeights.Bold : FontWeights.Normal,
            Foreground = isToday
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1967D2"))
                : isCurrentMonth
                    ? Brushes.Black
                    : Brushes.Gray,
            Margin = new Thickness(2, 0, 0, 3)
        });

        // Tilføj farvede brikker for alle events denne dag
        if (itemsByDate.TryGetValue(date, out var dayItems))
        {
            foreach (var item in dayItems)
            {
                var pill = new Border
                {
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(item.Color)),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 1, 4, 1),
                    Margin = new Thickness(0, 1, 0, 1),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    ToolTip = $"{item.Type}\n{item.Org.Name} – {item.Event.Title}\nStatus: {item.Event.Status}",
                    Child = new TextBlock
                    {
                        Text = $"{item.Org.Name}: {item.Event.Title}",
                        Foreground = Brushes.White,
                        FontSize = 11,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    }
                };

                // Klik på en brik for at åbne organisationen/eventet
                var targetOrg = item.Org;
                var targetEvent = item.Event;
                pill.MouseLeftButtonUp += (_, _) =>
{
    OrganizationsList.SelectedItem = targetOrg;
    MainTabs.SelectedIndex = 2;
    EventsGrid.SelectedItem = targetEvent;
};

                stack.Children.Add(pill);
            }
        }

        cellBorder.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = stack
        };

        MonthCalendarGrid.Children.Add(cellBorder);
    }
}

    // --- Commit & Hjælpere ---

    private void CommitCurrentEditorState()
    {
        if (_currentOrg is null) return;
        _currentOrg.Name = OrgNameBox.Text;
        _currentOrg.OrganizationType = OrgTypeBox.Text;
        _currentOrg.Address = OrgAddressBox.Text;
        _currentOrg.PostalCode = OrgZipBox.Text;
        _currentOrg.City = OrgCityBox.Text;

        CommitContactEditor();
        CommitEventEditor();
    }

    private void CommitContactEditor()
    {
        if (_currentContact is null) return;
        _currentContact.Name = ContactNameBox.Text;
        _currentContact.Title = ContactTitleBox.Text;
        _currentContact.Address = ContactAddressBox.Text;
        _currentContact.PostalCode = ContactZipBox.Text;
        _currentContact.City = ContactCityBox.Text;
        _currentContact.Note = ContactNoteBox.Text;
    }

    private void CommitEventEditor()
    {
        
    }

    private static decimal ParseDecimal(string text)
    {
        var normalized = text.Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            StatusText.Text = "Søger efter opdateringer...";
            var result = await _updateChecker.CheckForUpdateAsync("brianstrate", "crmapp");

            if (!result.UpdateAvailable)
            {
                StatusText.Text = $"Seneste version er installeret ({result.CurrentVersion}).";
                return;
            }

            var answer = MessageBox.Show(
                $"Ny version {result.LatestVersion} er klar (du har {result.CurrentVersion}).\nVil du åbne releases-siden?",
                "Opdatering tilgængelig",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes && Uri.TryCreate(result.ReleasePageUrl, UriKind.Absolute, out var uri))
            {
                Process.Start(new ProcessStartInfo(uri.ToString())
                {
                    UseShellExecute = true
                });
                StatusText.Text = $"Åbnede release {result.LatestVersion}.";
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Update-tjek fejlede: {ex.Message}";
        }
    }
}