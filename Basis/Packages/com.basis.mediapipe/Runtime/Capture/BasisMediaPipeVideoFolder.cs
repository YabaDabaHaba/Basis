using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Basis.MediaPipe
{
    /// <summary>
    /// The folder of videos the tracker can play instead of a webcam (Videos\Basis Tracking), and the request file in it
    /// that switches a running tracker to a source. VXRC's Tools~/try-video fills the folder and writes the request.
    /// </summary>
    public static class BasisMediaPipeVideoFolder
    {
        /// <summary>Starts a source name that is a video in the folder rather than a webcam.</summary>
        public const string Prefix = "Video: ";

        private const string RequestFile = "play.txt";
        private static readonly string[] Extensions = { ".mp4", ".m4v", ".mov", ".webm" };

        public static string FolderPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Basis Tracking");

        public static bool IsVideo(string sourceName) =>
            !string.IsNullOrEmpty(sourceName) && sourceName.StartsWith(Prefix, StringComparison.Ordinal);

        public static string FilePath(string sourceName) => Path.Combine(FolderPath, sourceName.Substring(Prefix.Length));

        /// <summary>The folder's videos as source names, in name order; none when the folder doesn't exist.</summary>
        public static List<string> SourceNames()
        {
            if (!Directory.Exists(FolderPath)) return new List<string>();
            return Directory.EnumerateFiles(FolderPath)
                .Where(file => Extensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
                .Select(file => Prefix + Path.GetFileName(file))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Takes (reads and deletes) a waiting request for a source: a video's source name or a webcam's.</summary>
        public static bool TryTakeRequest(out string sourceName)
        {
            sourceName = null;
            string path = Path.Combine(FolderPath, RequestFile);
            if (!File.Exists(path)) return false;
            try
            {
                sourceName = File.ReadAllText(path).Trim();
                File.Delete(path);
            }
            catch (IOException)
            {
                return false;   // still being written; the next check takes it
            }
            return sourceName.Length > 0;
        }
    }
}
