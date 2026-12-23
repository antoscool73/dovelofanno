using DoveLoFanno.Data;
using DoveLoFanno.Library;
using DoveLoFanno.Ratings;

namespace DoveLoFanno.Server;

/// <summary>
/// Libreria in background: scansione all'avvio, ogni notte alle 5, a richiesta e (solo le registrazioni) a fine
/// registrazione; copie per il browser una alla volta, solo per i file che qualcuno vuole guardare.
/// </summary>
public sealed class LibraryHost(ServerContext ctx, ILogger<LibraryHost> log) : BackgroundService
{
    readonly SemaphoreSlim scanWake = new(0);
    readonly SemaphoreSlim copyWake = new(0);
    volatile bool fullScanRequested = true;     // la prima volta all'avvio
    volatile bool recordingsChanged;

    public LibraryScanner Scanner { get; } = new(ctx.Library, ctx.Works, ctx.Tools, ctx.Clock);
    public bool Scanning { get; private set; }
    public ScanReport? LastReport { get; private set; }
    public DateTimeOffset? LastScanAt { get; private set; }
    public string CopyStatus { get; private set; } = "";

    /// <summary>Rilegge tutte le cartelle appena possibile.</summary>
    public void ScanNow()
    {
        fullScanRequested = true;
        scanWake.Release();
    }

    /// <summary>Una registrazione è finita: entra nella libreria senza rileggere le cartelle.</summary>
    public void RecordingFinished()
    {
        recordingsChanged = true;
        scanWake.Release();
    }

    // chi ha chiesto la copia, per avvisarlo quando è pronta (24/11/2026, Antonio: «dove sta adesso?»). Solo in memoria:
    // dopo un riavvio del server una copia ripresa avvisa tutti i profili.
    readonly System.Collections.Concurrent.ConcurrentDictionary<long, long?> copyFor = new();

    public void CopyQueued(long itemId, long? profileId)
    {
        copyFor[itemId] = profileId;
        copyWake.Release();
    }

    protected override Task ExecuteAsync(CancellationToken ct)
    {
        ctx.Scheduler.Finished += (_, _) => RecordingFinished();
        ctx.Library.RequeueInterruptedCopies();
        return Task.WhenAll(ScanLoopAsync(ct), CopyLoopAsync(ct), Daily.RunAsync(ctx.Clock, 5, ScanNow, ct));
    }

    ILibraryTmdb? Tmdb()
    {
        string key = ctx.Settings.Get("TmdbKey");
        return key.Length > 0 ? new TmdbClient(ctx.Http, key) : null;
    }

    async Task ScanLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (fullScanRequested)
                {
                    fullScanRequested = false;
                    recordingsChanged = false;
                    Scanning = true;
                    var r = await Scanner.ScanAsync(Tmdb(), ct);
                    ImdbRatingsForLibrary();
                    LastReport = r;
                    LastScanAt = ctx.Clock.GetUtcNow();
                    log.LogInformation("Libreria: {Files} file in {Folders} cartelle, {New} nuovi, {Missing} mancanti, {Matched} riconosciuti, {Unmatched} da sistemare, {Recordings} registrazioni {Error}",
                        r.Files, r.Folders, r.New, r.Missing, r.Matched, r.Unmatched, r.Recordings, r.Error);
                }
                else if (recordingsChanged)
                {
                    recordingsChanged = false;
                    int n = await Scanner.SyncRecordingsAsync(ct);
                    if (n > 0) log.LogInformation("Libreria: {Count} registrazioni aggiunte", n);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) { log.LogError(ex, "Errore nella scansione della libreria"); }
            finally { Scanning = false; }
            try { await scanWake.WaitAsync(ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>
    /// Voti IMDb anche per le serie e i film della libreria che non passano in guida, dal file di IMDb che il servizio dei
    /// voti ha già scaricato (solo se i voti IMDb sono attivi: la licenza del file è personale).
    /// </summary>
    void ImdbRatingsForLibrary()
    {
        string file = Path.Combine(ctx.DataDir, "ratings", "title.ratings.tsv.gz");
        if (ctx.Settings.Get("ImdbRatings") != "1" || !File.Exists(file)) return;
        var need = ctx.Library.WorksWithoutImdbRating();
        if (need.Count == 0) return;
        var found = ImdbRatings.Read(file, need.Select(x => x.ImdbId).ToHashSet());
        int n = 0;
        foreach (var (work, imdb) in need)
            if (found.TryGetValue(imdb, out var r) && r.Votes > 0) { ctx.Library.SetImdbRating(work, r.Rating, r.Votes); n++; }
        if (n > 0) log.LogInformation("Libreria: voto IMDb per {Count} opere", n);
    }

    /// <summary>Dove vanno le copie nuove: la cartella scelta in Impostazioni › Cartelle o quella predefinita, tra le registrazioni.</summary>
    public string CopiesDir => ctx.Settings.Get("CopiesDir") is { Length: > 0 } d ? d : ctx.Library.DefaultCopiesDir;

    /// <summary>La cartella scelta si vede (disco collegato, NAS acceso).</summary>
    public bool CopiesDirReachable => CopiesDir == ctx.Library.DefaultCopiesDir ? ctx.Library.DefaultDirReady()
        : CopiesDir == ctx.Library.OwnCopiesDir || File.Exists(Path.Combine(CopiesDir, LibraryStore.CopiesMarker));

    long lastCopyCheck;

    /// <summary>Copie cancellate da fuori in una cartella di rete: si guarda a parte, al massimo ogni 30 secondi, senza far aspettare gli elenchi.</summary>
    public void CheckCopiesSoon()
    {
        long now = Environment.TickCount64, last = Interlocked.Read(ref lastCopyCheck);
        if (last != 0 && now - last < 30_000 || Interlocked.CompareExchange(ref lastCopyCheck, now, last) != last) return;
        _ = Task.Run(() =>
        {
            try { ctx.Library.ForgetLostCopies(); }
            catch (Exception ex) { log.LogWarning("Copie per il browser non controllate: {Error}", ex.Message); }
        });
    }

    /// <summary>Un nome libero: nella cartella scelta può scrivere anche un altro server con gli stessi numeri.</summary>
    static string FreeName(string dir, long id)
    {
        for (int n = 1; ; n++)
        {
            string f = Path.Combine(dir, n == 1 ? $"{id}.mp4" : $"{id}_{n}.mp4");
            if (!File.Exists(f)) return f;
        }
    }

    async Task CopyLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            while (ctx.Library.NextCopy() is { } next)
            {
                var (id, path) = next;
                var probe = ctx.Library.StoredProbe(id);
                if (probe == null) { ctx.Library.SetCopy(id, "failed"); continue; }
                string dir = CopiesDir;
                string tmp = Path.Combine(dir, $"{id}.{Environment.MachineName}.tmp.mp4");
                var how = MediaProbe.Decide(path, probe);
                ctx.Library.SetCopy(id, "working");
                CopyStatus = how switch { Playback.Full => "Ricodifica completa", Playback.Audio => "Ricodifica dell'audio", _ => "Copia" } + " di " + Path.GetFileName(path);
                log.LogInformation("Copia per il browser ({How}) di {File}", how, path);
                int code;
                bool noSpace = false;
                try
                {
                    if (!CopiesDirReachable) throw new IOException("la cartella delle copie non si raggiunge: " + dir);
                    if (dir == ctx.Library.DefaultCopiesDir) ctx.Library.CreateDefaultDir(); else Directory.CreateDirectory(dir);
                    // in coda da un po': nel frattempo una registrazione può aver preso lo spazio
                    long size = File.Exists(path) ? new FileInfo(path).Length : 0;
                    noSpace = !CopyPlan.For(how, CopyPlan.Estimate(how, size, probe), DoveLoFanno.Recording.DiskFree.Bytes(dir), 0, 0, ctx.Settings.GetInt("MinFreeGB")).Fits;
                    code = noSpace ? -1 : await ctx.Tools.RunFfmpegAsync(MediaProbe.CopyArgs(path, tmp, probe, how), Path.Combine(ctx.LogDir, $"copia-{id}.log"), ct);
                }
                catch (OperationCanceledException) { TryDelete(tmp); ctx.Library.SetCopy(id, "queued"); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception) { code = -1; log.LogWarning("Copia non riuscita: {Error}", ex.Message); }
                copyFor.TryRemove(id, out long? who);
                string title = ctx.Library.Item(id, null, sidecarFiles: false) is { } it ? (it.Subtitle.Length > 0 ? $"{it.Title} · {it.Subtitle}" : it.Title) : Path.GetFileNameWithoutExtension(path);
                if (code == 0 && File.Exists(tmp))
                {
                    string done = FreeName(dir, id);
                    File.Move(tmp, done);
                    ctx.Library.SetCopy(id, "done", done);
                    ctx.Notifications.Add(who, "library", $"Pronto da guardare: «{title}»", "Preparato per il browser: si apre nel player", $"/guarda/{id}", ctx.Clock.GetUtcNow());
                }
                else if (noSpace)
                {
                    ctx.Library.SetCopy(id, "needed");
                    log.LogWarning("Copia per il browser di {File} non fatta: spazio insufficiente in {Dir}", path, dir);
                    ctx.Notifications.Add(who, "library", $"Non preparato: «{title}»", "Sul disco non c'è più posto per la copia: libera spazio e riprova", $"/guarda/{id}", ctx.Clock.GetUtcNow());
                }
                else
                {
                    TryDelete(tmp);
                    ctx.Library.SetCopy(id, "failed");
                    log.LogWarning("Copia per il browser di {File} non riuscita (ffmpeg {Code})", path, code);
                    ctx.Notifications.Add(who, "library", $"Non preparato: «{title}»", "Il file non si legge o la copia non è riuscita", $"/guarda/{id}", ctx.Clock.GetUtcNow());
                }
                CopyStatus = "";
            }
            try { await copyWake.WaitAsync(TimeSpan.FromMinutes(1), ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
