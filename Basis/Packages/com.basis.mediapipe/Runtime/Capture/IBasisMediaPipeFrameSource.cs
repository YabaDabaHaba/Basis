using UnityEngine;

namespace Basis.MediaPipe
{
    /// <summary>Where the tracker's pictures come from: a webcam (a virtual one such as OBS's too) or a video file.</summary>
    public interface IBasisMediaPipeFrameSource
    {
        /// <summary>The picture being shown now, for its size; null until the source has one.</summary>
        Texture Texture { get; }

        /// <summary>True, with the picture, once per new frame; false while nothing new has arrived.</summary>
        bool TryTakeFrame(out Texture frame);

        void Stop();
    }
}
