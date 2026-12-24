using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using SFB;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

public partial class UmaViewerUI
{
    // 剧情播放 CutIn 离线渲染（逐帧 Seek + RenderFrame -> ffmpeg rawvideo，单次播放）
    private GameObject _cutInRenderDialog;
    private Dropdown _cutInRenderResolution, _cutInRenderFrameRate, _cutInRenderBitrate, _cutInRenderEncoder;

    private bool storyRenderActive, storyRenderCapturing, storyRenderCancelled, storyRenderAudioRecording;
    private LiveRenderSettings storyRenderSettings;
    private string storyRenderOutput, storyRenderFfmpeg, storyRenderTempFolder, storyRenderVideoFile, storyRenderAudioFile, storyRenderError;
    private int storyRenderFrame, storyRenderTotalFrames, storyRenderSampleRate, storyRenderAudioSamples;
    private int storyRenderPreviousFps, storyRenderPreviousVsync;
    private float storyRenderPreviousCaptureDelta, storyRenderPreviousFixedDelta;
    private bool storyRenderPreviousBackground;
    private AudioConfiguration storyRenderPreviousAudio;
    private LiveFfmpegProcess storyRenderEncoder;
    private BinaryWriter storyRenderAudio;
    private LiveVideoFrameWriter storyRenderWriter;
    private Texture2D storyRenderReadback;
    private GameObject storyRenderProgress;
    private Text storyRenderStatus;
    private Button storyRenderClose;
    private bool storyRenderEnvSaved;

    private void OpenCutInRenderDialog()
    {
        if (storyPlaying || storyRenderActive || storySelectedEntry == null) return;
        if (Application.platform == RuntimePlatform.Android)
        {
            ShowMessage("CutIn 渲染目前仅支持桌面端", UIMessageType.Error);
            return;
        }
        if (!LiveRenderSettings.FfmpegDetected)
        {
            ShowMessage(LiveRenderSettings.FfmpegMissingMessage, UIMessageType.Error);
            return;
        }
        if (_cutInRenderDialog == null)
        {
            var template = LiveSelectPannel.transform.root.GetComponentsInChildren<Dropdown>(true).First();
            _cutInRenderDialog = new GameObject("CutIn render settings", typeof(RectTransform), typeof(Image));
            Transform parent = storyEntryPanel ? storyEntryPanel.transform : LiveSelectPannel.transform;
            _cutInRenderDialog.transform.SetParent(parent, false);
            _cutInRenderDialog.layer = parent.gameObject.layer;
            var shade = _cutInRenderDialog.GetComponent<RectTransform>();
            shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one; shade.offsetMin = shade.offsetMax = Vector2.zero;
            _cutInRenderDialog.GetComponent<Image>().color = new Color(0, 0, 0, .7f);
            var panel = LiveRenderUI.Panel("Render settings", shade, new Vector2(740, 450));
            LiveRenderUI.Text("Render CutIn", panel, new Vector2(0, 180), new Vector2(680, 40), 26);
            // CutIn 以 16:9 渲染，只提供 16:9 分辨率
            _cutInRenderResolution = RenderChoice(template, panel, "Resolution", 100,
                LiveRenderSettings.ResolutionLabels.Take(4).ToArray(), 1);
            _cutInRenderFrameRate = RenderChoice(template, panel, "Frame rate", 40,
                LiveRenderSettings.FrameRates.Select(f => f + " fps").ToArray(), 2);
            _cutInRenderBitrate = RenderChoice(template, panel, "Video bitrate", -20,
                LiveRenderSettings.Bitrates.Select(b => b + " Mbps").ToArray(), 2);
            try
            {
                _encoderIndices = LiveRenderSettings.AvailableEncoders(LiveRenderSettings.RequireFfmpeg());
                var labels = _encoderIndices.Select(i => LiveRenderSettings.EncoderLabels[i]).ToArray();
                _cutInRenderEncoder = RenderChoice(template, panel, "Encoder", -80, labels, 0);
            }
            catch (Exception failure)
            {
                Destroy(_cutInRenderDialog); _cutInRenderDialog = null;
                ShowMessage(failure.Message, UIMessageType.Error);
                return;
            }
            LiveRenderUI.Text("Audio: AAC / 320 kbps / stereo", panel, new Vector2(0, -128), new Vector2(670, 30), 17);
            LiveRenderUI.Button("Cancel", panel, new Vector2(-145, -183), () => _cutInRenderDialog.SetActive(false));
            LiveRenderUI.Button("Render MP4", panel, new Vector2(145, -183), ChooseCutInRenderDirectory);
        }
        _cutInRenderDialog.SetActive(true);
        _cutInRenderDialog.transform.SetAsLastSibling();
    }

    private void ChooseCutInRenderDirectory()
    {
        if (storyPlaying || storyRenderActive || storySelectedEntry == null) return;
        var settings = ReadCutInRenderSettings();
        try { settings.Validate(); LiveRenderSettings.RequireFfmpeg(); }
        catch (Exception error) { ShowMessage(error.Message, UIMessageType.Error); return; }
        var directories = StandaloneFileBrowser.OpenFolderPanel("Render output folder",
            Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), false);
        if (directories.Length == 0 || string.IsNullOrWhiteSpace(directories[0])) return;
        if (_cutInRenderDialog != null) _cutInRenderDialog.SetActive(false);
        BeginCutInRender(settings, directories[0]);
    }

    private LiveRenderSettings ReadCutInRenderSettings()
    {
        var resolution = LiveRenderSettings.Resolutions[_cutInRenderResolution.value];
        string encoder = _encoderIndices != null && _encoderIndices.Length > 0 && _cutInRenderEncoder.value >= 0 &&
                         _cutInRenderEncoder.value < _encoderIndices.Length
            ? LiveRenderSettings.Encoders[_encoderIndices[_cutInRenderEncoder.value]]
            : LiveRenderSettings.Encoders[0];
        return new LiveRenderSettings
        {
            Width = resolution.x, Height = resolution.y,
            Fps = LiveRenderSettings.FrameRates[_cutInRenderFrameRate.value],
            BitrateMbps = LiveRenderSettings.Bitrates[_cutInRenderBitrate.value],
            Encoder = encoder
        };
    }

    private void BeginCutInRender(LiveRenderSettings settings, string directory)
    {
        if (storyPlaying || storyRenderActive || storySelectedEntry == null) return;
        try
        {
            settings.Validate();
            LiveRenderSettings.RequireFfmpeg();
            RefreshStoryEntryAvailability();
            if (!storyEntryPlay.interactable) throw new InvalidOperationException("所选 CutIn 不可播放或资源不可用");
            CreateCutInRenderProgress();
            StartCoroutine(RunCutInRender(settings, directory));
        }
        catch (Exception error)
        {
            ShowMessage(error.Message, UIMessageType.Error);
        }
    }

    private void CreateCutInRenderProgress()
    {
        if (storyRenderProgress != null) Destroy(storyRenderProgress);
        storyRenderProgress = new GameObject("CutIn render progress", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasScaler));
        DontDestroyOnLoad(storyRenderProgress);
        storyRenderProgress.layer = 5;
        var canvas = storyRenderProgress.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
        var scaler = storyRenderProgress.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        var blocker = new GameObject("Render input blocker", typeof(RectTransform), typeof(Image));
        blocker.transform.SetParent(storyRenderProgress.transform, false);
        var rect = (RectTransform)blocker.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        blocker.GetComponent<Image>().color = new Color(0, 0, 0, .45f);
        var panel = LiveRenderUI.Panel("Render progress", storyRenderProgress.transform, new Vector2(680, 250));
        storyRenderStatus = LiveRenderUI.Text("Progress", panel, new Vector2(0, 25), new Vector2(630, 150), 22);
        storyRenderClose = LiveRenderUI.Button("Cancel", panel, new Vector2(0, -82), () =>
        {
            storyRenderCancelled = true;
            storyRenderClose.interactable = false;
            storyRenderStatus.text = "Cancelling...";
        });
    }

    private void PrepareCutInRenderAudio()
    {
        if (!storyRenderActive || storyRenderAudioRecording || storyRenderAudio != null) return;
        try
        {
            storyRenderSampleRate = UnityEngine.AudioSettings.outputSampleRate;
            if (UnityEngine.AudioSettings.speakerMode != AudioSpeakerMode.Stereo)
                throw new InvalidOperationException("Stereo audio output was not initialized");
            if (!AudioRenderer.Start()) throw new InvalidOperationException("Could not start offline audio recording");
            storyRenderAudioRecording = true;
            storyRenderAudio = new BinaryWriter(File.Create(storyRenderAudioFile));
            WriteCutInWaveHeader(0);
        }
        catch (Exception failure)
        {
            storyRenderError = failure.Message;
        }
    }

    private void WriteCutInWaveHeader(int samples)
    {
        if (storyRenderAudio == null) return;
        long previous = storyRenderAudio.BaseStream.Position; storyRenderAudio.BaseStream.Position = 0;
        storyRenderAudio.Write(Encoding.ASCII.GetBytes("RIFF")); storyRenderAudio.Write(36 + samples * 8);
        storyRenderAudio.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        storyRenderAudio.Write(16); storyRenderAudio.Write((short)3); storyRenderAudio.Write((short)2);
        storyRenderAudio.Write(storyRenderSampleRate); storyRenderAudio.Write(storyRenderSampleRate * 8);
        storyRenderAudio.Write((short)8); storyRenderAudio.Write((short)32);
        storyRenderAudio.Write(Encoding.ASCII.GetBytes("data")); storyRenderAudio.Write(samples * 8);
        storyRenderAudio.BaseStream.Position = System.Math.Max(44, previous);
    }

    private void CaptureCutInRenderAudio(int maximum)
    {
        if (!storyRenderAudioRecording || storyRenderAudio == null) return;
        int count = AudioRenderer.GetSampleCountForCaptureFrame();
        using (var buffer = new NativeArray<float>(count * 2, Allocator.Temp))
        {
            if (!AudioRenderer.Render(buffer)) throw new InvalidOperationException("Offline audio rendering failed");
            int write = System.Math.Min(count, maximum - storyRenderAudioSamples);
            if (write <= 0) return;
            var samples = buffer.ToArray();
            var bytes = new byte[write * 8];
            Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
            storyRenderAudio.Write(bytes);
            storyRenderAudioSamples += write;
        }
    }

    private static string CutInRenderFileName(UmaDatabaseController.StoryMenuEntry entry)
    {
        string raw = entry?.JapaneseTitle ?? entry?.Key ?? "CutIn";
        var invalid = Path.GetInvalidFileNameChars();
        string title = new string(raw.Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray()).Trim().TrimEnd('.');
        if (title.Length > 80) title = title.Substring(0, 80).TrimEnd('.');
        return "CutIn_" + title + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".mp4";
    }

    private IEnumerator RunCutInRender(LiveRenderSettings settings, string directory)
    {
        storyRenderSettings = settings;
        storyRenderFrame = 0; storyRenderAudioSamples = 0;
        storyRenderError = null; storyRenderCancelled = false; storyRenderCapturing = false;
        storyRenderAudioRecording = false; storyRenderEnvSaved = false;
        string failureMessage = null;
        var routine = RunCutInRenderCore(settings, directory);
        while (true)
        {
            bool moved;
            try { moved = routine.MoveNext(); }
            catch (OperationCanceledException) { storyRenderCancelled = true; break; }
            catch (Exception failure)
            {
                failureMessage = failure.Message;
                Debug.LogError("[CutInRender] " + failure);
                break;
            }
            if (!moved) break;
            yield return routine.Current;
        }
        (routine as IDisposable)?.Dispose();
        try { RestoreCutInRenderEnvironment(storyRenderEnvSaved); }
        catch (Exception cleanup) { Debug.LogException(cleanup); }
        bool ok = failureMessage == null && !storyRenderCancelled;
        if (storyRenderProgress != null)
        {
            storyRenderStatus.text = storyRenderCancelled ? "Render cancelled."
                : ok ? "Saved\n" + storyRenderOutput : "Render failed\n" + failureMessage;
            storyRenderClose.GetComponentInChildren<Text>().text = "Close";
            storyRenderClose.onClick.RemoveAllListeners();
            storyRenderClose.onClick.AddListener(() =>
            {
                if (storyRenderProgress != null) Destroy(storyRenderProgress);
                storyRenderProgress = null;
            });
            storyRenderClose.interactable = true;
        }
        Debug.Log(ok ? "[CutInRender] Saved " + storyRenderOutput + " (" + storyRenderFrame + " frames)"
            : "[CutInRender] " + (storyRenderCancelled ? "Cancelled" : "Failed: " + failureMessage));
    }

    private IEnumerator RunCutInRenderCore(LiveRenderSettings settings, string directory)
    {
        storyRenderFfmpeg = LiveRenderSettings.RequireFfmpeg();
        storyRenderStatus.text = "Checking encoder...";
        var check = Task.Run(() => settings.VerifyEncoder(storyRenderFfmpeg));
        while (!check.IsCompleted) { if (storyRenderCancelled) break; yield return null; }
        if (storyRenderCancelled) throw new OperationCanceledException();
        if (check.IsFaulted) throw check.Exception.GetBaseException();

        Directory.CreateDirectory(directory);
        storyRenderTempFolder = Path.Combine(directory, ".umaviewer-cutin-render-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(storyRenderTempFolder);
        storyRenderVideoFile = Path.Combine(storyRenderTempFolder, "video.mp4");
        storyRenderAudioFile = Path.Combine(storyRenderTempFolder, "audio.wav");
        storyRenderOutput = Path.Combine(directory, CutInRenderFileName(storySelectedEntry));

        storyRenderPreviousFps = Application.targetFrameRate; storyRenderPreviousVsync = QualitySettings.vSyncCount;
        storyRenderPreviousCaptureDelta = Time.captureDeltaTime; storyRenderPreviousFixedDelta = Time.fixedDeltaTime;
        storyRenderPreviousBackground = Application.runInBackground; storyRenderPreviousAudio = UnityEngine.AudioSettings.GetConfiguration();
        storyRenderEnvSaved = true;
        Application.runInBackground = true;
        var configuration = storyRenderPreviousAudio;
        configuration.speakerMode = AudioSpeakerMode.Stereo; configuration.sampleRate = 48000;
        if ((configuration.speakerMode != storyRenderPreviousAudio.speakerMode || configuration.sampleRate != storyRenderPreviousAudio.sampleRate)
            && !UnityEngine.AudioSettings.Reset(configuration))
            throw new InvalidOperationException("Could not initialize 48 kHz stereo audio");
        Time.captureDeltaTime = 1f / settings.Fps; Time.fixedDeltaTime = 1f / settings.Fps;
        Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;

        storyRenderActive = true;
        storyRenderStatus.text = "Loading CutIn...";
        RefreshStoryEntryAvailability();
        if (!storyEntryPlay.interactable) throw new InvalidOperationException("所选 CutIn 不可播放或资源不可用");
        StartStoryEntry();
        if (!storyPlaying) throw new InvalidOperationException("Story playback did not start");

        double deadline = Time.realtimeSinceStartupAsDouble + 600;
        while (!(storyReady && storyActivePart?.CutIn != null))
        {
            if (!storyPlaying || storyRenderCancelled || storyRenderError != null) break;
            if (Time.realtimeSinceStartupAsDouble > deadline) { storyRenderError = "CutIn preparation timed out"; break; }
            yield return null;
        }
        if (storyRenderError != null) throw new Exception(storyRenderError);
        if (!storyPlaying || storyRenderCancelled) throw new OperationCanceledException();
        var cutIn = storyActivePart.CutIn;
        if (!storyRenderAudioRecording)
        {
            PrepareCutInRenderAudio();
            if (storyRenderError != null) throw new Exception(storyRenderError);
        }
        storyRenderTotalFrames = Mathf.Max(1, Mathf.CeilToInt(cutIn.Duration * settings.Fps));
        storyRenderReadback = new Texture2D(settings.Width, settings.Height, TextureFormat.RGB24, false);

        string arguments = "-hide_banner -loglevel warning -nostats -n -f rawvideo -pixel_format rgb24" +
            " -video_size " + settings.Width + "x" + settings.Height +
            " -framerate " + settings.Fps + " -i pipe:0 -filter_threads 0 -vf vflip -an " +
            settings.EncoderArguments + " -threads 0 -movflags +faststart " + LiveRenderSettings.Quote(storyRenderVideoFile);
        storyRenderEncoder = new LiveFfmpegProcess(storyRenderFfmpeg, arguments, pipeInput: true);
        storyRenderWriter = new LiveVideoFrameWriter(storyRenderEncoder.Input, settings.Width * settings.Height * 3, true);

        var eof = new WaitForEndOfFrame();
        float frameDelta = 1f / settings.Fps;
        while (storyRenderFrame < storyRenderTotalFrames)
        {
            if (storyRenderCancelled) throw new OperationCanceledException();
            if (!storyPlaying || storyActivePart?.CutIn == null || storyActivePart.CutIn != cutIn)
                throw new OperationCanceledException();
            if (storyRenderFrame > 0)
            {
                cutIn.Advance(frameDelta, false, false, -1f);
                if (cutIn.Finished) break;
            }
            var rt = storyActivePart.Texture;
            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            storyRenderReadback.ReadPixels(new Rect(0, 0, settings.Width, settings.Height), 0, 0, false);
            storyRenderReadback.Apply(false, false);
            var data = storyRenderWriter.Rent();
            var raw = storyRenderReadback.GetRawTextureData<byte>();
            raw.CopyTo(data);
            storyRenderWriter.Submit(data);
            RenderTexture.active = previous;
            storyRenderFrame++;
            CaptureCutInRenderAudio((int)System.Math.Round((double)storyRenderFrame * storyRenderSampleRate / settings.Fps));
            storyRenderStatus.text = "Rendering CutIn\n" + storyRenderFrame + " / " + storyRenderTotalFrames +
                " frames  (" + (100f * storyRenderFrame / storyRenderTotalFrames).ToString("F1") + "%)\n" +
                settings.Width + " x " + settings.Height + "  |  " + settings.Fps + " fps  |  " + settings.BitrateMbps + " Mbps";
            yield return eof;
        }
        storyRenderWriter.ThrowIfFailed();
        if (storyRenderFrame == 0) throw new InvalidOperationException("CutIn 未产生可渲染帧");
        if (storyRenderCancelled) throw new OperationCanceledException();

        storyRenderStatus.text = "Finalizing...";
        int wanted = (int)System.Math.Round((double)storyRenderFrame * storyRenderSampleRate / settings.Fps);
        while (storyRenderAudioSamples < wanted)
        {
            CaptureCutInRenderAudio(wanted);
            if (storyRenderAudioSamples < wanted) yield return null;
        }
        if (storyRenderAudioRecording) { AudioRenderer.Stop(); storyRenderAudioRecording = false; }
        if (storyRenderAudio != null) { WriteCutInWaveHeader(storyRenderAudioSamples); storyRenderAudio.Dispose(); storyRenderAudio = null; }
        storyRenderWriter.Complete();
        while (!storyRenderWriter.Completion.IsCompleted) yield return null;
        storyRenderWriter.ThrowIfFailed();
        if (storyRenderWriter.WrittenFrames != storyRenderFrame)
            throw new InvalidOperationException("Video encoder frame count mismatch");
        storyRenderWriter.Dispose(); storyRenderWriter = null;

        storyRenderStatus.text = "Finalizing MP4...";
        storyRenderEncoder.CloseInput();
        var encoder = storyRenderEncoder;
        string ffmpeg = storyRenderFfmpeg, videoFile = storyRenderVideoFile, audioFile = storyRenderAudioFile;
        string tempFolder = storyRenderTempFolder, output = storyRenderOutput;
        int frames = storyRenderFrame;
        bool cancelled = storyRenderCancelled;
        Task finalization = Task.Run(() =>
        {
            int timeout = System.Math.Max(300000, (int)((double)frames / settings.Fps * 12000));
            if (!encoder.WaitForExit(timeout)) throw new TimeoutException("Encoder did not finish within " + timeout + " ms");
            if (encoder.ExitCode != 0) throw new InvalidOperationException("Video encoding failed: " + encoder.Output);
            if (cancelled) return;
            string destination = Path.Combine(tempFolder, "complete.mp4");
            string mux = "-hide_banner -loglevel error -nostdin -n -i " + LiveRenderSettings.Quote(videoFile) +
                " -i " + LiveRenderSettings.Quote(audioFile) +
                " -map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -b:a 320k -t " +
                ((double)frames / settings.Fps).ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                " -movflags +faststart " + LiveRenderSettings.Quote(destination);
            LiveFfmpegProcess.Run(ffmpeg, mux, 180000, "Audio/video mux failed");
            if (!cancelled) File.Move(destination, output);
        });
        while (!finalization.IsCompleted) yield return null;
        if (finalization.IsFaulted) throw finalization.Exception.GetBaseException();
        if (storyRenderCancelled) throw new OperationCanceledException();
    }

    private void RestoreCutInRenderEnvironment(bool settingsSaved)
    {
        storyRenderCapturing = false;
        if (storyRenderAudioRecording) { AudioRenderer.Stop(); storyRenderAudioRecording = false; }
        if (storyRenderAudio != null)
        {
            try { WriteCutInWaveHeader(storyRenderAudioSamples); } catch { }
            storyRenderAudio.Dispose(); storyRenderAudio = null;
        }
        try { storyRenderWriter?.Abort(); storyRenderWriter?.Dispose(); } catch { }
        storyRenderWriter = null;
        try { storyRenderEncoder?.Dispose(); } catch { }
        storyRenderEncoder = null;
        if (storyRenderReadback != null) { Destroy(storyRenderReadback); storyRenderReadback = null; }
        if (settingsSaved)
        {
            Time.captureDeltaTime = storyRenderPreviousCaptureDelta; Time.fixedDeltaTime = storyRenderPreviousFixedDelta;
            Application.targetFrameRate = storyRenderPreviousFps; QualitySettings.vSyncCount = storyRenderPreviousVsync;
            Application.runInBackground = storyRenderPreviousBackground;
            if (UnityEngine.AudioSettings.speakerMode != storyRenderPreviousAudio.speakerMode || UnityEngine.AudioSettings.outputSampleRate != storyRenderPreviousAudio.sampleRate)
                UnityEngine.AudioSettings.Reset(storyRenderPreviousAudio);
        }
        storyRenderActive = false;
        if (storyPlaying) CloseStoryPlayback();
        try
        {
            if (!string.IsNullOrEmpty(storyRenderTempFolder) && Directory.Exists(storyRenderTempFolder))
                Directory.Delete(storyRenderTempFolder, true);
        }
        catch (Exception) { }
    }
}
