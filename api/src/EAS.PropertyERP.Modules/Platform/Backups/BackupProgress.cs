namespace EAS.PropertyERP.Modules.Platform.Backups;

/// <summary>What the progress window shows. Percent and the ETA cover the whole backup; the bytes are the current step's.</summary>
public sealed record BackupProgressView(
    bool Running, Guid? RunId, int Step, int Steps, string StepName, double Percent,
    long StepTotalBytes, long StepDoneBytes, int? EtaSeconds, DateTimeOffset? StartedAt);

/// <summary>
/// The one backup that runs now, in memory (singleton). Step 1 copies the database, step 2 zips it, step 3 saves,
/// step 4 (when Google Drive is connected) uploads the zip.
/// shortcut: one API process holds the state (the Hangfire server runs in it); with several app servers, move it to a table.
/// </summary>
public sealed class BackupProgress
{
    private static readonly string[] Names = ["Starting", "Database", "Zip and password", "Saving", "Google Drive"];
    private static readonly TimeSpan QueuedTimeout = TimeSpan.FromMinutes(2);

    private readonly Lock _gate = new();
    private bool _queued, _running;
    private Guid? _runId;
    private int _step, _steps = 3;
    private long _total, _done;          // whole job: step 1 and step 2 each count the database size
    private long _stepTotal, _stepDone;
    private DateTimeOffset? _startedAt, _queuedAt;

    /// <summary>A manual backup was asked for: show "Starting" until the job picks it up. False when one is already on.</summary>
    public bool TryQueue(DateTimeOffset now)
    {
        lock (_gate)
        {
            ExpireQueue(now);
            if (_queued || _running) return false;
            (_queued, _queuedAt, _step, _steps, _startedAt) = (true, now, 0, 3, now);
            return true;
        }
    }

    public bool TryBegin(Guid runId, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (_running) return false;
            (_queued, _running, _runId, _step, _steps, _startedAt) = (false, true, runId, 0, 3, now);
            (_total, _done, _stepTotal, _stepDone) = (0, 0, 0, 0);
            return true;
        }
    }

    public void Step(int step, long stepTotal, long jobTotal)
    {
        lock (_gate)
        {
            if (step > 1) _done += _stepTotal;   // the last step is finished
            (_step, _stepTotal, _stepDone, _total) = (step, Math.Max(0, stepTotal), 0, Math.Max(1, jobTotal));
        }
    }

    /// <summary>4 when the zip also goes to Google Drive.</summary>
    public void SetSteps(int steps)
    {
        lock (_gate) _steps = steps;
    }

    public void Advance(long stepDone)
    {
        lock (_gate) _stepDone = Math.Clamp(stepDone, 0, _stepTotal);
    }

    public void End()
    {
        lock (_gate) (_queued, _running, _runId, _step, _startedAt) = (false, false, null, 0, null);
    }

    public BackupProgressView View(DateTimeOffset now)
    {
        lock (_gate)
        {
            ExpireQueue(now);
            if (!_queued && !_running) return new BackupProgressView(false, null, 0, _steps, "", 0, 0, 0, null, null);
            var done = _done + _stepDone;
            var percent = _step == 0 ? 0 : Math.Min(99, 100.0 * done / Math.Max(1, _total));
            int? eta = null;
            var elapsed = (now - (_startedAt ?? now)).TotalSeconds;
            if (_step is 1 or 2 or 4 && done > 0 && elapsed >= 2)   // the first seconds give a wild guess: show none
                eta = (int)Math.Ceiling((_total - done) / (done / elapsed));
            return new BackupProgressView(true, _runId, _step, _steps, Names[_step], Math.Round(percent, 1), _stepTotal, _stepDone, eta, _startedAt);
        }
    }

    private void ExpireQueue(DateTimeOffset now)
    {
        if (_queued && !_running && now - _queuedAt > QueuedTimeout) _queued = false;   // the job never started (no worker)
    }
}
