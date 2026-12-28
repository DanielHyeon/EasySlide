using System;
using System.IO;
using NetOffice.OfficeApi.Enums;
using NetOffice.PowerPointApi;

namespace OfficeLib;

public partial class PowerPoint
{
    // As at the show's end.
    private const int EndProbeMs = 1000;

    /// <summary>The window of the slide show this wrapper ran last still stands. No call to PowerPoint.</summary>
    public bool SlideShowWindowStands => currentSlideShowWindow != IntPtr.Zero && IsSameWindow(currentSlideShowWindow, currentSlideShowProcessId);

    /// <summary>
    /// Begins the preview pictures of a deck, made one a turn (SlideImageWork.Step). The slide count and the verse markers
    /// are read from the file: LoadVerses has them at once. No call to PowerPoint. Null for a file it cannot read so.
    /// </summary>
    public SlideImageWork BeginSlideImages(string path, string prefix)
    {
        // Read before the file: a save meanwhile leaves the record and the markers older than the file.
        SlideImageManifest.SourceVersion source = SlideImageManifest.ReadSource(path);
        DateTime? lastWrite = GetLastWriteBeforeRead(path);
        SlideNotesFile deck = source == null ? null : SlideNotesFile.Read(path);
        if (deck == null) return null;
        int count = deck.Notes.Count;
        var verses = new int[MAX_VERSE_NUMBER + 1];
        var markers = new int[count + 1, 1];
        ResetVerses(MAX_VERSE_NUMBER, 0, ref verses, ref markers);
        ParseVerses(slide => deck.Notes[slide - 1], count, ref verses, ref markers);
        StoreCachedVerses(path, lastWrite, complete: true, count, MAX_VERSE_NUMBER, verses, markers);
        var marks = new int[count];
        for (int slide = 1; slide <= count; slide++) marks[slide - 1] = markers[slide, 0];
        Directory.CreateDirectory(Path.GetDirectoryName(prefix));
        DropSlideImages(prefix, count);
        return new SlideImageWork(this, path, prefix, source, marks, GetSlideExportSize(deck.Width, deck.Height));
    }

    /// <summary>Another version's pictures are not to be shown while the new ones are made.</summary>
    public static void DropSlideImages(string prefix, int count)
    {
        SlideImageManifest.Invalidate(prefix);
        for (int slide = 1; slide <= count; slide++) DeleteDiskCopy(SlideImageManifest.ImagePath(prefix, slide));
    }

    /// <summary>
    /// A deck's preview pictures, one call of Step each, so that keys and clicks go between them: while PowerPoint plays a
    /// video, each call to it takes about 67 ms (a138). UI thread only.
    /// </summary>
    public sealed class SlideImageWork
    {
        private readonly PowerPoint wrapper;
        private readonly SlideImageManifest.SourceVersion source;
        private readonly int[] markers;
        private readonly System.Drawing.Size size;
        private _Presentation presentation;
        private Slides slides;
        private bool stepping, ended;
        private int givenUp;

        public string FilePath { get; }
        public string Prefix { get; }
        public int Count => markers.Length;
        /// <summary>The pictures made: slides 1 to this one.</summary>
        public int Made { get; private set; }

        /// <summary>The file was not saved again since the work began: its pictures are of one version only.</summary>
        public bool IsCurrent => source.Matches(SlideImageManifest.ReadSource(FilePath));

        internal SlideImageWork(PowerPoint wrapper, string path, string prefix, SlideImageManifest.SourceVersion source, int[] markers, System.Drawing.Size size)
        {
            (this.wrapper, FilePath, Prefix, this.source, this.markers, this.size) = (wrapper, path, prefix, source, markers, size);
        }

        /// <summary>One turn: the file is opened, a picture is made, or, after the last one, the file is closed. False when
        /// nothing is left to do, also after a failure (then Made is less than Count).</summary>
        public bool Step()
        {
            // A picture is short, as a slide step is; only the opening gets the long limits.
            using PowerPointGate gate = PowerPointGate.Enter(slides == null ? PowerPointCallWeight.Heavy : PowerPointCallWeight.Light, "make a slide picture of " + Path.GetFileName(FilePath));
            if (gate == null) return true; // (not responding: asked again on a later turn)
            stepping = true;
            bool more = false;
            try
            {
                if (Made == Count || ended) return false;
                if (slides == null)
                {
                    Open();
                }
                else
                {
                    Slide slide = slides[Made + 1];
                    try { slide.Export(SlideImageManifest.ImagePath(Prefix, Made + 1), "JPG", size.Width, size.Height); }
                    finally { ReleaseProxy(slide); }
                    if (++Made == Count && IsCurrent) SlideImageManifest.Commit(Prefix, source, Count, markers);
                }
                more = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"SlideImageWork: slide {Made + 1} of '{FilePath}': {ex.Message}");
                // Given up or busy: opened again on a later turn, and on from this slide; not for ever.
                more = (PowerPointCallLimit.CurrentAbandoned || IsBusyOrCancelled(ex)) && ++givenUp < 3;
                Close();
            }
            finally
            {
                stepping = false;
                if (!more || ended) Close();
            }
            return more && !ended;
        }

        /// <summary>The rest is not made; the file is closed (after the running turn, when a message sent to the app during
        /// its call ends the work). leaveOpen: no call to PowerPoint here, the show's end asks it first and closes the file.</summary>
        public void End(bool leaveOpen = false)
        {
            ended = true;
            if (stepping || presentation == null) return;
            if (!leaveOpen && !PowerPointGate.NotResponding)
            {
                if (ProbePowerPoint(EndProbeMs, out string detail) == PowerPointAnswer.NotResponding)
                {
                    PowerPointGate.NoteNotResponding("'close " + Path.GetFileName(FilePath) + "': PowerPoint did not answer (" + detail + ")");
                }
                else
                {
                    using PowerPointGate gate = PowerPointGate.Enter(PowerPointCallWeight.Light, "close " + Path.GetFileName(FilePath));
                    if (gate != null) Close();
                }
            }
            if (presentation != null) presentationsToClose.Add(presentation); // (closed when PowerPoint answers)
            (slides, presentation) = (null, null);
        }

        // Untitled, as the show's copies: whether the user has the file open is not asked (two calls a presentation).
        private void Open()
        {
            if (!IsCurrent) throw new IOException("the file was saved again");
            Presentations collection = wrapper.prePowerPointApp.Presentations;
            try
            {
                presentation = OpenShowCopy(collection, FilePath, MsoTriState.msoFalse, sourceIsOpen: false);
            }
            catch
            {
                if (PowerPointCallLimit.CurrentAbandoned) wrapper.RememberCancelledOpen(null);
                ReleaseProxy(collection);
                throw;
            }
            KeepOpenedThrough(presentation, collection);
            slides = presentation.Slides;
        }

        // The slides are released with their presentation, after its close: a close can be given up, a release waits for
        // PowerPoint however long that takes.
        private void Close()
        {
            wrapper.ClosePresentation(ref presentation);
            slides = null;
        }
    }
}
