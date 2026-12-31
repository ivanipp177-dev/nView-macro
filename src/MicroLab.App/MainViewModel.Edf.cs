using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using MicroLab.Core;
using MicroLab.Core.Licensing;
using MicroLab.Imaging;
using MicroLab.Recording;
using MicroLab.Session;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Windows;

namespace MicroLab.App;

public sealed partial class MainViewModel
{
    private bool CanDeleteEdfRawFilesNow() => !IsEdfCapturing && !IsEdfSaving && !IsEdfPreprocessing;

    [RelayCommand(CanExecute = nameof(CanDeleteEdfRawFilesNow))]
    private void DeleteEdfRawFiles()
    {
        string scope = DeleteEdfAllSessions ? "во всех сессиях текущего пользователя" : "в этой сессии";
        if (MessageBox.Show(Application.Current.MainWindow,
                $"Удалить временные RAW-файлы EDF {scope}? Готовые снимки и результаты обработки не удаляются.",
                "Удаление временных RAW-файлов", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        string? currentFolder = _sessionService.Current?.Record.Folder;
        string parentFolder = string.IsNullOrWhiteSpace(_preferences.SessionDirectory)
            ? ActiveCaptureDirectory()
            : _preferences.SessionDirectory;
        if (string.IsNullOrWhiteSpace(currentFolder)) currentFolder = ActiveCaptureDirectory();
        RawFileCleanup result = SessionWorkspace.DeleteEdfRawFiles(parentFolder, _identity.UserName,
            currentFolder, DeleteEdfAllSessions);
        Status = $"Удалено RAW-файлов: {result.RemovedFiles}.";
        if (result.FailedFiles.Count > 0)
            Warning = $"Не удалось удалить {result.FailedFiles.Count} RAW-файл(ов): " + string.Join("; ", result.FailedFiles.Take(5));
        else if (result.RemovedFiles == 0)
            Status = "В выбранной области временных RAW-файлов EDF не найдено.";
        RecordSessionEvent("edf", Status);
    }

    [ObservableProperty] private bool _isEdfVideoMaking;
    [ObservableProperty] private int _edfVideoProgressPercent;

    public string EdfVideoButtonText => IsEdfVideoMaking
        ? $"Собирается видео… {EdfVideoProgressPercent}%"
        : "Сделать видео стека";

    partial void OnIsEdfVideoMakingChanged(bool value)
    {
        OnPropertyChanged(nameof(EdfVideoButtonText));
        MakeEdfVideoCommand.NotifyCanExecuteChanged();
    }

    partial void OnEdfVideoProgressPercentChanged(int value) =>
        OnPropertyChanged(nameof(EdfVideoButtonText));

    private bool CanMakeEdfVideoNow() =>
        !IsEdfCapturing && !IsEdfSaving && !IsEdfPreprocessing && !IsEdfVideoMaking
        && HasLicensedFeature(LicenseFeatures.Edf)
        && ResolveEdfStackFolderForVideo() is not null;

    /// <summary>
    /// «Сделать видео стека»: ролик из кадров последнего сохранённого EDF-стека в порядке захвата.
    /// Ролик сохраняется в корне текущей сессии рядом с фото (EDF_…_video.mp4) и очисткой *.raw не удаляется.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanMakeEdfVideoNow))]
    private async Task MakeEdfVideoAsync()
    {
        string? folder = ResolveEdfStackFolderForVideo();
        if (folder is null)
        {
            Warning = "Не найден сохранённый EDF-стек с кадрами. Сначала захватите стек EDF.";
            return;
        }

        EdfCaptureStackManifest manifest;
        try
        {
            string manifestPath = Path.Combine(folder, "stack.json");
            var options = new JsonSerializerOptions
                { Converters = { new JsonStringEnumConverter() } };
            manifest = JsonSerializer.Deserialize<EdfCaptureStackManifest>(
                File.ReadAllText(manifestPath), options)
                ?? throw new InvalidDataException("Пустой манифест стека.");
        }
        catch (Exception ex)
        {
            Warning = "Не удалось прочитать манифест EDF-стека (stack.json): " + ex.Message;
            return;
        }

        var files = manifest.Frames.Select(f => Path.Combine(folder, f.FileName)).ToList();
        if (files.Count == 0 || files.Any(f => !File.Exists(f)))
        {
            Warning = "В папке EDF-стека не хватает кадров (*.raw). Видео собрать нельзя.";
            return;
        }

        string stackName = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        string output = Path.Combine(ActiveCaptureDirectory(), stackName + "_video.mp4");
        double fps = FrameSequenceVideoWriter.ClampFps(_preferences.EdfVideoFps);
        int total = files.Count;
        var progress = new Progress<int>(done =>
            EdfVideoProgressPercent = total > 0 ? done * 100 / total : 0);
        IsEdfVideoMaking = true;
        EdfVideoProgressPercent = 0;
        Status = $"Собираю видео EDF-стека: {total} кадров, {fps:0.0} к/с, не выше 1920×1080…";
        try
        {
            await Task.Run(() => FrameSequenceVideoWriter.Write(
                output, manifest.Width, manifest.Height, manifest.Format, manifest.Stride,
                files, fps, VideoCodec.H264, progress: progress));
            Status = $"Видео EDF-стека сохранено: {output}";
            RecordSessionEvent("edf", Status);
        }
        catch (Exception ex)
        {
            Warning = "Не удалось собрать видео EDF-стека: " + ex.Message;
        }
        finally
        {
            IsEdfVideoMaking = false;
            RefreshEdfCaptureState();
        }
    }

    /// <summary>Папка видео-доступного стека: последний захваченный в этой сессии либо новейший на диске.</summary>
    private string? ResolveEdfStackFolderForVideo()
    {
        if (LastEdfStackPath is { } last && EdfStackFolderReadyForVideo(last)) return last;
        string stacksFolder = Path.Combine(ActiveCaptureDirectory(), "EDF_Stacks");
        if (!Directory.Exists(stacksFolder)) return null;
        foreach (string dir in Directory.EnumerateDirectories(stacksFolder, "EDF_*")
            .OrderByDescending(d => Directory.GetLastWriteTimeUtc(d)))
        {
            if (EdfStackFolderReadyForVideo(dir)) return dir;
        }
        return null;
    }

    private static bool EdfStackFolderReadyForVideo(string folder) =>
        Directory.Exists(folder)
        && File.Exists(Path.Combine(folder, "stack.json"))
        && Directory.EnumerateFiles(folder, "frame_*.raw").Take(2).Count() == 2;

    public EdfSettingsDraft CreateEdfSettingsDraft()
    {
        if (!IsOpen || _session.Camera is not { } open)
            throw new InvalidOperationException("Откройте камеру, чтобы настроить EDF.");
        Resolution? selected = MatchResolution(open.Info.Resolutions, _preferences.EdfResolution)
            ?? open.CurrentResolution
            ?? SelectedResolution;
        IEnumerable<Resolution> resolutions = open.Info.Resolutions;
        return new EdfSettingsDraft(
            _identity.UserName,
            resolutions,
            selected,
            _preferences.EdfMaxFramesLow,
            _preferences.EdfMaxFramesHigh,
            _preferences.EdfIntervalLowMs,
            _preferences.EdfIntervalHighMs,
            _preferences.EdfCountdownCount,
            _preferences.EdfCountdownIntervalMs,
            _preferences.EdfShowDebugInfo,
            _preferences.EdfDeleteStackFramesOnNewSession,
            _preferences.EdfGenerateVideo,
            _preferences.EdfVideoFps);
    }

    public void ApplyEdfSettings(EdfSettingsDraft draft)
    {
        draft.Normalize();
        if (draft.HasResolutions)
            _preferences.EdfResolution = draft.SelectedResolution?.Resolution;
        _preferences.EdfMaxFramesLow = draft.MaxFramesLow;
        _preferences.EdfMaxFramesHigh = draft.MaxFramesHigh;
        _preferences.EdfIntervalLowMs = draft.IntervalLowMs;
        _preferences.EdfIntervalHighMs = draft.IntervalHighMs;
        _preferences.EdfCountdownCount = draft.CountdownCount;
        _preferences.EdfCountdownIntervalMs = (int)Math.Round(draft.CountdownStepSeconds * 1000,
            MidpointRounding.AwayFromZero);
        _preferences.EdfShowDebugInfo = draft.ShowDebugInfo;
        _preferences.EdfDeleteStackFramesOnNewSession = draft.DeleteStackFramesOnNewSession;
        _preferences.EdfGenerateVideo = draft.GenerateVideo;
        _preferences.EdfVideoFps = draft.VideoFps;
        _preferences.Save();
        bool switched = TryApplyEdfResolution(out Resolution? applied);
        Status = switched && applied is { } resolution
            ? $"Настройки EDF сохранены. Разрешение по умолчанию {resolution.Width}×{resolution.Height}. На панели «Камера» его можно сменить, не меняя это значение."
            : "Настройки EDF сохранены.";
    }

    private void ApplySavedEdfResolutionDefault()
    {
        if (!IsOpen || IsRecording || IsEdfCapturing || IsEdfSaving || _session.Camera is not { } camera) return;
        if (MatchResolution(camera.Info.Resolutions, _preferences.EdfResolution) is not { } resolution) return;
        if (camera.CurrentResolution == resolution)
        {
            _syncing = true;
            SelectedResolution = resolution;
            _syncing = false;
            return;
        }
        try
        {
            _session.ChangeResolution(resolution);
            _session.Settings.VideoResolution = resolution;
            _syncing = true;
            SelectedResolution = resolution;
            _syncing = false;
        }
        catch (Exception ex)
        {
            Warning = "Не удалось применить разрешение EDF по умолчанию: " + ex.Message;
        }
    }

    private bool TryApplyEdfResolution(out Resolution? applied)
    {
        applied = null;
        if (_preferences.EdfResolution is not { } wanted) return false;
        if (!IsOpen || IsRecording || IsEdfCapturing || IsEdfSaving || _session.Camera is not { } camera)
            return false;
        if (MatchResolution(camera.Info.Resolutions, wanted) is not { } resolution) return false;
        if (camera.CurrentResolution != resolution)
        {
            _session.ChangeResolution(resolution);
            _syncing = true;
            SelectedResolution = resolution;
            _syncing = false;
        }
        applied = camera.CurrentResolution ?? resolution;
        return true;
    }

    private static Resolution? MatchResolution(IEnumerable<Resolution> available, Resolution? saved)
    {
        if (saved is not { Width: > 0, Height: > 0 } wanted) return null;
        foreach (Resolution item in available)
        {
            if (item.Width == wanted.Width && item.Height == wanted.Height)
                return item;
        }
        return null;
    }

    private string DeletePreviousEdfStacks(string keepFolder)
    {
        if (!_preferences.EdfDeleteStackFramesOnNewSession || IsEdfCapturing || IsEdfSaving)
            return "";
        DiscardIdleEdfStackFrames();
        var cleanup = SessionWorkspace.DeleteOtherStackFrames(
            _preferences.SessionDirectory, _identity.UserName, keepFolder);
        if (cleanup.FailedFolders.Count > 0)
            Warning = "Не удалось удалить временные RAW-стеки: " + string.Join("; ", cleanup.FailedFolders);
        if (cleanup.RemovedFolders.Count == 0) return "";
        RecordSessionEvent("edf", "Удалены временные RAW-стеки предыдущих сеансов: " +
            string.Join("; ", cleanup.RemovedFolders));
        return $" Удалены временные RAW-стеки: {cleanup.RemovedFolders.Count}.";
    }
}
