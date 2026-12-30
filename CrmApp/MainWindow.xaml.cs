using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using CrmApp.Data;
using CrmApp.Models;
using CrmApp.Services;
using Microsoft.Win32;

namespace CrmApp;

public partial class MainWindow : Window
{
    private readonly DatabaseService _db = new();
    private readonly List<Organization> _allOrganizations = [];
    private readonly ObservableCollection<Organization> _filteredOrganizations = [];

    private Organization? _currentOrg;
    private ContactPerson? _currentContact;
    private GrantEvent? _currentEvent;
    private bool _isBinding;

    public MainWindow()
    {
        InitializeComponent();
        EventStatusBox.ItemsSource = Enum.GetValues<GrantStatus>();
        OrganizationsList.ItemsSource = _filteredOrganizations;

        _db.Initialize();
        ReloadOrganizations();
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
        CommitCurrentEditorState();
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
        CommitCurrentEditorState();
        var org = new Organization { Name = "Ny organisation" };
        _allOrganizations.Add(org);
        _filteredOrganizations.Add(org);
        OrganizationsList.SelectedItem = org;
        OrgNameBox.Focus();
        OrgNameBox.SelectAll();
    }

    private void DeleteOrganization_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null) return;
        if (MessageBox.Show($"Slet '{_currentOrg.Name}' og alle tilhørende kontakter/events?",
                "Bekræft sletning", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        if (_currentOrg.Id > 0)
            _db.DeleteOrganization(_currentOrg.Id);

        ReloadOrganizations();
        StatusText.Text = "Organisation slettet.";
    }

    // --- Kontaktpersoner ---

    private void ContactsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isBinding) return;
        CommitContactEditor();
        SelectContact(ContactsList.SelectedItem as ContactPerson);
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
    }

    private void DeleteContact_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null || _currentContact is null) return;
        if (_currentContact.Id > 0)
            _db.DeleteContact(_currentContact.Id);

        _currentOrg.Contacts.Remove(_currentContact);
        SelectContact(_currentOrg.Contacts.FirstOrDefault());
    }

    private void AddPhone_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null) return;
        var phone = NewPhoneBox.Text.Trim();
        if (phone.Length == 0) return;

        _currentContact.Phones.Add(phone);
        NewPhoneBox.Clear();
    }

    private void RemovePhone_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null || PhonesList.SelectedItem is not string phone) return;
        _currentContact.Phones.Remove(phone);
    }

    private void AddEmail_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null) return;
        var email = NewEmailBox.Text.Trim();
        if (email.Length == 0) return;

        _currentContact.Emails.Add(email);
        NewEmailBox.Clear();
    }

    private void RemoveEmail_Click(object sender, RoutedEventArgs e)
    {
        if (_currentContact is null || EmailsList.SelectedItem is not string email) return;
        _currentContact.Emails.Remove(email);
    }

    // --- Events & Ansøgninger ---

    private void EventsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isBinding) return;
        CommitEventEditor();
        SelectEvent(EventsGrid.SelectedItem as GrantEvent);
    }

    private void SelectEvent(GrantEvent? ev)
    {
        _currentEvent = ev;
        EventTitleBox.Text = ev?.Title ?? string.Empty;
        EventStatusBox.SelectedItem = ev?.Status ?? GrantStatus.Afventer;
        EventFollowUpPicker.SelectedDate = ev?.FollowUpDate?.ToDateTime(TimeOnly.MinValue);
        EventAppliedDatePicker.SelectedDate = ev?.AppliedDate?.ToDateTime(TimeOnly.MinValue);
        EventDeadlinePicker.SelectedDate = ev?.ApplicationDeadline?.ToDateTime(TimeOnly.MinValue);
        EventAppliedAmountBox.Text = ev is null ? "0" : ev.AppliedAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventGrantedAmountBox.Text = ev is null ? "0" : ev.GrantedAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventPaidAmountBox.Text = ev is null ? "0" : ev.PaidAmount.ToString("0.##", CultureInfo.CurrentCulture);
        EventDraftBox.Text = ev?.ApplicationDraft ?? string.Empty;
    }

    private void AddEvent_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null) return;
        CommitEventEditor();

        var ev = new GrantEvent { Title = "Nyt event / ansøgning" };
        _currentOrg.Events.Add(ev);
        EventsGrid.SelectedItem = ev;
        SelectEvent(ev);
        EventTitleBox.Focus();
    }

    private void DeleteEvent_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null || _currentEvent is null) return;
        if (_currentEvent.Id > 0)
            _db.DeleteEvent(_currentEvent.Id);

        _currentOrg.Events.Remove(_currentEvent);
        SelectEvent(_currentOrg.Events.FirstOrDefault());
    }

    // --- Gem & Backup ---

    private void SaveAll_Click(object sender, RoutedEventArgs e)
    {
        if (_currentOrg is null) return;
        CommitCurrentEditorState();

        var orgId = _db.SaveOrganization(_currentOrg);
        foreach (var contact in _currentOrg.Contacts)
            _db.SaveContact(orgId, contact);
        foreach (var ev in _currentOrg.Events)
            _db.SaveEvent(orgId, ev);

        _isBinding = true;
        ReloadOrganizations(orgId);
        _isBinding = false;
        StatusText.Text = $"Gemt kl. {DateTime.Now:HH:mm:ss}.";
    }

    private void BackupDatabase_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Vælg mappe til database-backup" };
        if (dialog.ShowDialog() != true) return;

        var savedFile = _db.BackupDatabase(dialog.FolderName);
        StatusText.Text = $"Backup gemt: {savedFile}";
        MessageBox.Show($"Backup oprettet:\n{savedFile}", "Backup fuldført", MessageBoxButton.OK, MessageBoxImage.Information);
    }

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
        if (_currentEvent is null) return;
        _currentEvent.Title = EventTitleBox.Text;
        _currentEvent.Status = EventStatusBox.SelectedItem is GrantStatus s ? s : GrantStatus.Afventer;
        _currentEvent.FollowUpDate = EventFollowUpPicker.SelectedDate is DateTime f ? DateOnly.FromDateTime(f) : null;
        _currentEvent.AppliedDate = EventAppliedDatePicker.SelectedDate is DateTime a ? DateOnly.FromDateTime(a) : null;
        _currentEvent.ApplicationDeadline = EventDeadlinePicker.SelectedDate is DateTime d ? DateOnly.FromDateTime(d) : null;
        _currentEvent.AppliedAmount = ParseDecimal(EventAppliedAmountBox.Text);
        _currentEvent.GrantedAmount = ParseDecimal(EventGrantedAmountBox.Text);
        _currentEvent.PaidAmount = ParseDecimal(EventPaidAmountBox.Text);
        _currentEvent.ApplicationDraft = EventDraftBox.Text;
    }

    private static decimal ParseDecimal(string text)
    {
        var normalized = text.Trim().Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m;
    }
    private readonly UpdateChecker _updateChecker = new();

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
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.ToString())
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