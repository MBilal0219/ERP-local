namespace EAS.PropertyERP.Core.Backups;

/// <summary>
/// The whole-database backup settings (platform only, one row, no TenantId, no RLS): a backup holds every company,
/// so only EAS staff see or change it.
/// </summary>
public class BackupSettings
{
    public Guid Id { get; set; }
    public bool Enabled { get; set; }
    /// <summary>Where the zips go. Point it at a Google Drive (or OneDrive) folder to get an off-site copy.</summary>
    public string Folder { get; set; } = "";
    /// <summary>Time of day, Pakistan time. A backup missed because the computer was off runs when the app starts.</summary>
    public TimeOnly DailyAt { get; set; }
    /// <summary>The zip password, encrypted with ASP.NET Data Protection. Never sent back to a browser.</summary>
    public string? PasswordCipher { get; set; }
    /// <summary>Google Drive: the OAuth refresh token (Data Protection encrypted), the account and the "EAS Backups" folder.</summary>
    public string? DriveRefreshCipher { get; set; }
    public string? DriveEmail { get; set; }
    public string? DriveFolderId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid UpdatedBy { get; set; }
}

public static class BackupStatus
{
    public const string Running = "running";
    public const string Done = "done";
    public const string Failed = "failed";
}

public static class BackupTrigger
{
    public const string Auto = "auto";
    public const string Manual = "manual";
}

/// <summary>One backup attempt. A done run names its zip in the backup folder.</summary>
public class BackupRun
{
    public Guid Id { get; set; }
    public string Trigger { get; set; } = BackupTrigger.Auto;
    public string Status { get; set; } = BackupStatus.Running;
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? Folder { get; set; }
    public string? FileName { get; set; }
    /// <summary>Size of the zip.</summary>
    public long? SizeBytes { get; set; }
    /// <summary>Used size of the database when the backup started.</summary>
    public long? DataBytes { get; set; }
    public string? Error { get; set; }
    /// <summary>Kept forever: retention never deletes it.</summary>
    public bool Keep { get; set; }
    /// <summary>The copy in Google Drive; DriveError when the upload failed (the local zip is still good).</summary>
    public string? DriveFileId { get; set; }
    public string? DriveError { get; set; }
    public Guid? StartedBy { get; set; }
}
