using System;
using System.Collections.ObjectModel;

namespace CrmApp.Models;

public enum GrantStatus
{
    Afventer = 0,
    Bevilget = 1,
    Afvist = 2
}

public sealed class Organization
{
    public long Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string OrganizationType { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;

    public ObservableCollection<ContactPerson> Contacts { get; set; } = [];
    public ObservableCollection<GrantEvent> Events { get; set; } = [];
}

public sealed class ContactPerson
{
    public long Id { get; set; }
    public long OrganizationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string PostalCode { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;

    public ObservableCollection<string> Phones { get; set; } = [];
    public ObservableCollection<string> Emails { get; set; } = [];
}

public sealed class GrantEvent
{
    public long Id { get; set; }
    public long OrganizationId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DateOnly? FollowUpDate { get; set; }
    public DateOnly? AppliedDate { get; set; }
    public decimal AppliedAmount { get; set; }
    public GrantStatus Status { get; set; } = GrantStatus.Afventer;
    public decimal GrantedAmount { get; set; }
    public decimal PaidAmount { get; set; }
    public string ApplicationDraft { get; set; } = string.Empty;
    public DateOnly? ApplicationDeadline { get; set; }
}