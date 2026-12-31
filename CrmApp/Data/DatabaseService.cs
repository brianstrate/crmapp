using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using CrmApp.Models;
using Microsoft.Data.Sqlite;

namespace CrmApp.Data;

public sealed class DatabaseService
{
    private readonly string _dbPath;
    private readonly string _connectionString;

    public DatabaseService(string? customDbPath = null)
    {
        var appDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CrmApp");
        Directory.CreateDirectory(appDir);

        _dbPath = customDbPath ?? Path.Combine(appDir, "crm.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public string DatabasePath => _dbPath;

    public void Initialize()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA foreign_keys = ON;
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS organizations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                organization_type TEXT NOT NULL DEFAULT '',
                address TEXT NOT NULL DEFAULT '',
                postal_code TEXT NOT NULL DEFAULT '',
                city TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS contacts (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                organization_id INTEGER NOT NULL REFERENCES organizations(id) ON DELETE CASCADE,
                name TEXT NOT NULL,
                title TEXT NOT NULL DEFAULT '',
                address TEXT NOT NULL DEFAULT '',
                postal_code TEXT NOT NULL DEFAULT '',
                city TEXT NOT NULL DEFAULT '',
                note TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS contact_phones (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                contact_id INTEGER NOT NULL REFERENCES contacts(id) ON DELETE CASCADE,
                phone TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS contact_emails (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                contact_id INTEGER NOT NULL REFERENCES contacts(id) ON DELETE CASCADE,
                email TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS grant_events (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                organization_id INTEGER NOT NULL REFERENCES organizations(id) ON DELETE CASCADE,
                title TEXT NOT NULL DEFAULT '',
                follow_up_date TEXT NULL,
                applied_date TEXT NULL,
                applied_amount TEXT NOT NULL DEFAULT '0',
                status INTEGER NOT NULL DEFAULT 0,
                granted_amount TEXT NOT NULL DEFAULT '0',
                paid_amount TEXT NOT NULL DEFAULT '0',
                application_draft TEXT NOT NULL DEFAULT '',
                application_deadline TEXT NULL
            );
            """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Tager en sikker online-backup af SQLite-databasen til den valgte mappe.
    /// </summary>
    public string BackupDatabase(string backupFolder)
    {
        Directory.CreateDirectory(backupFolder);
        var fileName = $"crm_backup_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.db";
        var targetPath = Path.Combine(backupFolder, fileName);

        using var source = new SqliteConnection(_connectionString);
        using var destination = new SqliteConnection($"Data Source={targetPath}");

        source.Open();
        destination.Open();
        source.BackupDatabase(destination);

        return targetPath;
    }

    public List<Organization> GetAllOrganizations()
    {
        var result = new List<Organization>();
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, name, organization_type, address, postal_code, city FROM organizations ORDER BY name";
        using var reader = cmd.ExecuteReader();

        var byId = new Dictionary<long, Organization>();
        while (reader.Read())
        {
            var org = new Organization
            {
                Id = reader.GetInt64(0),
                Name = reader.GetString(1),
                OrganizationType = reader.GetString(2),
                Address = reader.GetString(3),
                PostalCode = reader.GetString(4),
                City = reader.GetString(5)
            };
            result.Add(org);
            byId[org.Id] = org;
        }

        LoadContacts(conn, byId);
        LoadEvents(conn, byId);
        return result;
    }

    private static void LoadContacts(SqliteConnection conn, Dictionary<long, Organization> orgsById)
    {
        var contactsById = new Dictionary<long, ContactPerson>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT id, organization_id, name, title, address, postal_code, city, note
                FROM contacts ORDER BY name
                """;
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var orgId = reader.GetInt64(1);
                if (!orgsById.TryGetValue(orgId, out var org)) continue;

                var contact = new ContactPerson
                {
                    Id = reader.GetInt64(0),
                    OrganizationId = orgId,
                    Name = reader.GetString(2),
                    Title = reader.GetString(3),
                    Address = reader.GetString(4),
                    PostalCode = reader.GetString(5),
                    City = reader.GetString(6),
                    Note = reader.GetString(7)
                };
                org.Contacts.Add(contact);
                contactsById[contact.Id] = contact;
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT contact_id, phone FROM contact_phones ORDER BY id";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (contactsById.TryGetValue(reader.GetInt64(0), out var contact))
                    contact.Phones.Add(reader.GetString(1));
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT contact_id, email FROM contact_emails ORDER BY id";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (contactsById.TryGetValue(reader.GetInt64(0), out var contact))
                    contact.Emails.Add(reader.GetString(1));
            }
        }
    }

    private static void LoadEvents(SqliteConnection conn, Dictionary<long, Organization> orgsById)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, organization_id, title, follow_up_date, applied_date, applied_amount,
                   status, granted_amount, paid_amount, application_draft, application_deadline
            FROM grant_events ORDER BY COALESCE(application_deadline, '9999-12-31')
            """;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var orgId = reader.GetInt64(1);
            if (!orgsById.TryGetValue(orgId, out var org)) continue;

            org.Events.Add(new GrantEvent
            {
                Id = reader.GetInt64(0),
                OrganizationId = orgId,
                Title = reader.GetString(2),
                FollowUpDate = ParseDate(reader.IsDBNull(3) ? null : reader.GetString(3)),
                AppliedDate = ParseDate(reader.IsDBNull(4) ? null : reader.GetString(4)),
                AppliedAmount = decimal.Parse(reader.GetString(5), System.Globalization.CultureInfo.InvariantCulture),
                Status = (GrantStatus)reader.GetInt32(6),
                GrantedAmount = decimal.Parse(reader.GetString(7), System.Globalization.CultureInfo.InvariantCulture),
                PaidAmount = decimal.Parse(reader.GetString(8), System.Globalization.CultureInfo.InvariantCulture),
                ApplicationDraft = reader.GetString(9),
                ApplicationDeadline = ParseDate(reader.IsDBNull(10) ? null : reader.GetString(10))
            });
        }
    }
    public long SaveOrganization(Organization org)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();
    using var tx = conn.BeginTransaction();

    using var cmd = conn.CreateCommand();
    cmd.Transaction = tx;

    if (org.Id == 0)
    {
        cmd.CommandText = """
            INSERT INTO organizations (name, organization_type, address, postal_code, city)
            VALUES ($name, $type, $addr, $zip, $city);
            SELECT last_insert_rowid();
            """;
    }
    else
    {
        cmd.CommandText = """
            UPDATE organizations
            SET name = $name, organization_type = $type, address = $addr,
                postal_code = $zip, city = $city
            WHERE id = $id;
            SELECT $id;
            """;
        cmd.Parameters.AddWithValue("$id", org.Id);
    }

    cmd.Parameters.AddWithValue("$name", org.Name.Trim());
    cmd.Parameters.AddWithValue("$type", org.OrganizationType.Trim());
    cmd.Parameters.AddWithValue("$addr", org.Address.Trim());
    cmd.Parameters.AddWithValue("$zip", org.PostalCode.Trim());
    cmd.Parameters.AddWithValue("$city", org.City.Trim());

    org.Id = Convert.ToInt64(cmd.ExecuteScalar());
    tx.Commit();
    return org.Id;
}

public void DeleteOrganization(long orgId)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = "PRAGMA foreign_keys = ON; DELETE FROM organizations WHERE id = $id;";
    cmd.Parameters.AddWithValue("$id", orgId);
    cmd.ExecuteNonQuery();
}

public long SaveContact(long orgId, ContactPerson contact)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();
    using var tx = conn.BeginTransaction();

    using (var cmd = conn.CreateCommand())
    {
        cmd.Transaction = tx;
        if (contact.Id == 0)
        {
            cmd.CommandText = """
                INSERT INTO contacts (organization_id, name, title, address, postal_code, city, note)
                VALUES ($orgId, $name, $title, $addr, $zip, $city, $note);
                SELECT last_insert_rowid();
                """;
        }
        else
        {
            cmd.CommandText = """
                UPDATE contacts
                SET name = $name, title = $title, address = $addr,
                    postal_code = $zip, city = $city, note = $note
                WHERE id = $id;
                SELECT $id;
                """;
            cmd.Parameters.AddWithValue("$id", contact.Id);
        }

        cmd.Parameters.AddWithValue("$orgId", orgId);
        cmd.Parameters.AddWithValue("$name", contact.Name.Trim());
        cmd.Parameters.AddWithValue("$title", contact.Title.Trim());
        cmd.Parameters.AddWithValue("$addr", contact.Address.Trim());
        cmd.Parameters.AddWithValue("$zip", contact.PostalCode.Trim());
        cmd.Parameters.AddWithValue("$city", contact.City.Trim());
        cmd.Parameters.AddWithValue("$note", contact.Note);

        contact.Id = Convert.ToInt64(cmd.ExecuteScalar());
        contact.OrganizationId = orgId;
    }

    // Erstat telefoner og e-mails for kontakten
    using (var del = conn.CreateCommand())
    {
        del.Transaction = tx;
        del.CommandText = """
            DELETE FROM contact_phones WHERE contact_id = $cid;
            DELETE FROM contact_emails WHERE contact_id = $cid;
            """;
        del.Parameters.AddWithValue("$cid", contact.Id);
        del.ExecuteNonQuery();
    }

    foreach (var phone in contact.Phones.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct())
    {
        using var ins = conn.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = "INSERT INTO contact_phones (contact_id, phone) VALUES ($cid, $phone);";
        ins.Parameters.AddWithValue("$cid", contact.Id);
        ins.Parameters.AddWithValue("$phone", phone);
        ins.ExecuteNonQuery();
    }

    foreach (var email in contact.Emails.Select(e => e.Trim()).Where(e => e.Length > 0).Distinct())
    {
        using var ins = conn.CreateCommand();
        ins.Transaction = tx;
        ins.CommandText = "INSERT INTO contact_emails (contact_id, email) VALUES ($cid, $email);";
        ins.Parameters.AddWithValue("$cid", contact.Id);
        ins.Parameters.AddWithValue("$email", email);
        ins.ExecuteNonQuery();
    }

    tx.Commit();
    return contact.Id;
}

public void DeleteContact(long contactId)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = "PRAGMA foreign_keys = ON; DELETE FROM contacts WHERE id = $id;";
    cmd.Parameters.AddWithValue("$id", contactId);
    cmd.ExecuteNonQuery();
}

public void RestoreDatabase(string backupFilePath)
{
    if (!File.Exists(backupFilePath))
        throw new FileNotFoundException("Backup-filen blev ikke fundet.", backupFilePath);

    var dbPath = DatabasePath;
    var dbDir = Path.GetDirectoryName(dbPath)!;
    Directory.CreateDirectory(dbDir);

    // Sikkerhedskopi før gendannelse
    var preRestoreBackup = Path.Combine(
        dbDir,
        "Backups",
        $"pre_restore_{DateTime.Now:yyyyMMdd_HHmmss}.db");
    Directory.CreateDirectory(Path.GetDirectoryName(preRestoreBackup)!);

    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

    if (File.Exists(dbPath))
        File.Copy(dbPath, preRestoreBackup, overwrite: true);

    File.Copy(backupFilePath, dbPath, overwrite: true);

    // Fjern eventuelle gamle WAL/SHM-filer så SQLite starter rent
    foreach (var suffix in new[] { "-wal", "-shm" })
    {
        var sidecar = dbPath + suffix;
        if (File.Exists(sidecar))
            File.Delete(sidecar);
    }

    Initialize();
}

public long SaveEvent(long orgId, GrantEvent ev)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();

    using var cmd = conn.CreateCommand();
    if (ev.Id == 0)
    {
        cmd.CommandText = """
            INSERT INTO grant_events (
                organization_id, title, follow_up_date, applied_date, applied_amount,
                status, granted_amount, paid_amount, application_draft, application_deadline
            )
            VALUES (
                $orgId, $title, $followUp, $appliedDate, $appliedAmt,
                $status, $grantedAmt, $paidAmt, $draft, $deadline
            );
            SELECT last_insert_rowid();
            """;
    }
    else
    {
        cmd.CommandText = """
            UPDATE grant_events
            SET title = $title, follow_up_date = $followUp, applied_date = $appliedDate,
                applied_amount = $appliedAmt, status = $status, granted_amount = $grantedAmt,
                paid_amount = $paidAmt, application_draft = $draft, application_deadline = $deadline
            WHERE id = $id;
            SELECT $id;
            """;
        cmd.Parameters.AddWithValue("$id", ev.Id);
    }

    var inv = System.Globalization.CultureInfo.InvariantCulture;
    cmd.Parameters.AddWithValue("$orgId", orgId);
    cmd.Parameters.AddWithValue("$title", ev.Title.Trim());
    cmd.Parameters.AddWithValue("$followUp", (object?)ev.FollowUpDate?.ToString("yyyy-MM-dd") ?? DBNull.Value);
    cmd.Parameters.AddWithValue("$appliedDate", (object?)ev.AppliedDate?.ToString("yyyy-MM-dd") ?? DBNull.Value);
    cmd.Parameters.AddWithValue("$appliedAmt", ev.AppliedAmount.ToString(inv));
    cmd.Parameters.AddWithValue("$status", (int)ev.Status);
    cmd.Parameters.AddWithValue("$grantedAmt", ev.GrantedAmount.ToString(inv));
    cmd.Parameters.AddWithValue("$paidAmt", ev.PaidAmount.ToString(inv));
    cmd.Parameters.AddWithValue("$draft", ev.ApplicationDraft);
    cmd.Parameters.AddWithValue("$deadline", (object?)ev.ApplicationDeadline?.ToString("yyyy-MM-dd") ?? DBNull.Value);

    ev.Id = Convert.ToInt64(cmd.ExecuteScalar());
    ev.OrganizationId = orgId;
    return ev.Id;
}

public void DeleteEvent(long eventId)
{
    using var conn = new SqliteConnection(_connectionString);
    conn.Open();
    using var cmd = conn.CreateCommand();
    cmd.CommandText = "DELETE FROM grant_events WHERE id = $id;";
    cmd.Parameters.AddWithValue("$id", eventId);
    cmd.ExecuteNonQuery();
}
    private static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParse(value, out var d) ? d : null;
}
