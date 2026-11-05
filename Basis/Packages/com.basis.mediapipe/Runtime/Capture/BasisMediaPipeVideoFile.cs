using UnityEngine;
using UnityEngine.Video;

namespace Basis.MediaPipe
{
    /// <summary>
    /// A video file played silently in a loop as if it were a webcam, so an avatar can copy the body and face in it.
    /// </summary>
    public sealed class BasisMediaPipeVideoFile : IBasisMediaPipeFrameSource
    {
        private readonly GameObject _host;
        private readonly VideoPlayer _player;
        private long _lastFrame = -1;

        private BasisMediaPipeVideoFile(string path)
        {
            _host = new GameObject("BasisMediaPipe video");
            Object.DontDestroyOnLoad(_host);
            _player = _host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.isLooping = true;
            _player.renderMode = VideoRenderMode.APIOnly;
            _player.audioOutputMode = VideoAudioOutputMode.None;
            _player.skipOnDrop = true;
            _player.errorReceived += (_, message) => BasisDebug.LogError($"BasisMediaPipe: video '{path}' failed: {message}");
            _player.Play();
        }

        /// <summary>Starts playing the folder's video by its source name, or returns null when the file is gone.</summary>
        public static BasisMediaPipeVideoFile TryOpen(string sourceName)
        {
            string path = BasisMediaPipeVideoFolder.FilePath(sourceName);
            if (!System.IO.File.Exists(path))
            {
                BasisDebug.LogError($"BasisMediaPipe: no video at '{path}'.");
                return null;
            }
            BasisDebug.Log($"BasisMediaPipe: playing video '{path}' in a loop.");
            return new BasisMediaPipeVideoFile(path);
        }

        public Texture Texture => _player != null && _player.isPrepared ? _player.texture : null;

        public bool TryTakeFrame(out Texture frame)
        {
            frame = Texture;
            if (frame == null || frame.width <= 16) return false;

            long current = _player.frame;
            if (current == _lastFrame) return false;
            _lastFrame = current;
            return true;
        }

        public void Stop()
        {
            if (_host == null) return;
            _player.Stop();
            Object.Destroy(_host);
        }
    }
}
