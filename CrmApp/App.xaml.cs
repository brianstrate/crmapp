using System;
using System.IO;
using System.Linq;
using System.Windows;
using CrmApp.Data;

namespace CrmApp;

public partial class App : Application
{
    private const int MaxBackupsToKeep = 30;

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            var db = new DatabaseService();
            if (File.Exists(db.DatabasePath))
            {
                var backupDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CrmApp",
                    "Backups");

                db.BackupDatabase(backupDir);
                PruneOldBackups(backupDir, MaxBackupsToKeep);
            }
        }
        catch
        {
            // Undgå at blokere lukning hvis backup fejler (kan evt. logges til fil)
        }

        base.OnExit(e);
    }

    private static void PruneOldBackups(string backupDir, int keepCount)
    {
        var files = new DirectoryInfo(backupDir)
            .GetFiles("crm_backup_*.db")
            .OrderByDescending(f => f.CreationTimeUtc)
            .Skip(keepCount);

        foreach (var file in files)
        {
            file.Delete();
        }
    }
}