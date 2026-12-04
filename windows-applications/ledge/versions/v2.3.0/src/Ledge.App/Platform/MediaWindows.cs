#if WINDOWS
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Ledge.App.Platform;

/// <summary>Media controls through Windows' system media session API (same one the volume flyout uses).</summary>
public sealed partial class WindowsPlatform
{
    GlobalSystemMediaTransportControlsSessionManager? _media;
    bool _mediaFailed;
    string? _thumbKey;
    byte[]? _thumb;

    async Task<GlobalSystemMediaTransportControlsSession?> Session()
    {
        if (_mediaFailed) return null;
        try
        {
            _media ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            return _media.GetCurrentSession();
        }
        catch (Exception ex) { Log.Error("media session", ex); _mediaFailed = true; return null; }
    }

    public async Task<MediaInfo?> GetMediaAsync()
    {
        var s = await Session();
        if (s == null) return null;
        try
        {
            var props = await s.TryGetMediaPropertiesAsync();
            if (props == null || string.IsNullOrWhiteSpace(props.Title)) return null;
            var playing = s.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var key = props.Title + "|" + props.Artist;
            if (key != _thumbKey)
            {
                _thumbKey = key;
                _thumb = null;
                if (props.Thumbnail != null)
                {
                    using var stream = await props.Thumbnail.OpenReadAsync();
                    var size = (uint)Math.Min(stream.Size, 8 * 1024 * 1024);
                    using var reader = new DataReader(stream);
                    await reader.LoadAsync(size);
                    var bytes = new byte[size];
                    reader.ReadBytes(bytes);
                    _thumb = bytes;
                }
            }
            return new MediaInfo { Title = props.Title, Artist = props.Artist ?? "", AppId = s.SourceAppUserModelId ?? "", IsPlaying = playing, Thumbnail = _thumb };
        }
        catch (Exception ex) { Log.Error("media info", ex); return null; }
    }

    public async Task MediaAsync(MediaAction action)
    {
        var s = await Session();
        var ok = false;
        try
        {
            if (s != null)
                ok = action switch
                {
                    MediaAction.Next => await s.TrySkipNextAsync(),
                    MediaAction.Previous => await s.TrySkipPreviousAsync(),
                    _ => await s.TryTogglePlayPauseAsync(),
                };
        }
        catch (Exception ex) { Log.Error("media command", ex); }
        if (!ok) MediaKey(action);
    }
}
#endif
