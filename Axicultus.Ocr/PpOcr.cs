using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Windows.Graphics.Imaging;
using Windows.Storage;

// PP-OCR on ONNX Runtime (a057): the PP-OCRv4 detection model finds the text boxes of a picture, the Korean PP-OCRv5
// recognition model reads each. The steps and numbers are those of the reference pipeline the models were measured
// with (RapidOCR 1.4.4 with its defaults, no direction classifier), so that what is read is the same.
// shortcut: boxes are upright rectangles (the reference takes the least rotated rectangle, and turns a box 1.5 times
// taller than wide on its side); lyrics under staves are level. Take rotated boxes if slanted text is to be read.
internal static class PpOcr
{
    private const int DetLeastSide = 736, RecHeight = 48, RecWidth = 320, RecBatch = 6;
    private const float MapThreshold = 0.3f, BoxThreshold = 0.5f, TextScore = 0.5f;
    // How far a box is widened beyond the text the detector marks. The reference's 1.6 cut the last syllable of lyric
    // lines short; measured on 947 score pictures of hymn and gospel song decks, 2.0 reads the most syllables right
    // (hymns 99.75% against 98.04% with 1.6; 2.4 and more read no better).
    private const float Unclip = 2.0f;

    private sealed record Picture(byte[] Bgr, int Width, int Height);
    private readonly record struct Box(int X, int Y, int Width, int Height);

    /// <summary>The model files, beside the helper.</summary>
    internal static string Folder => Path.Combine(AppContext.BaseDirectory, "Models");

    /// <summary>Reads the pictures; with <paramref name="whole"/> each picture is first read as one line of text, without
    /// looking for boxes (the chord symbols of a score, cut out one by one: the detector misses some of them).</summary>
    internal static async Task<int> RunAsync(string[] images, bool whole = false)
    {
        // (a few threads: the helper runs beside the show, and more of them make these small models no faster)
        using var options = new SessionOptions { IntraOpNumThreads = Math.Min(4, Environment.ProcessorCount) };
        using var detector = new InferenceSession(Path.Combine(Folder, "ch_PP-OCRv4_det_infer.onnx"), options);
        using var recognizer = new InferenceSession(Path.Combine(Folder, "korean_PP-OCRv5_rec_mobile.onnx"), options);
        // The recognizer's classes: nothing (0), the letters of the list, the space.
        string[] letters = ["", .. File.ReadAllLines(Path.Combine(Folder, "korean_dict.txt")), " "];

        var pages = new List<OcrPage>();
        foreach (var path in images)
        {
            try
            {
                var picture = await LoadAsync(path);
                var boxes = whole ? [new Box(0, 0, picture.Width, picture.Height)] : Detect(detector, picture);
                var texts = Recognize(recognizer, letters, picture, boxes);
                // (a whole picture the recognizer is not sure of may still be read in the boxes the detector finds)
                if (whole && texts[0].Length == 0) texts = Recognize(recognizer, letters, picture, boxes = Detect(detector, picture));
                pages.Add(new(path, null, [.. boxes.Zip(texts).Where(read => read.Second.Length > 0).Select(read =>
                    new OcrLine([new OcrWord(read.Second, read.First.X, read.First.Y, read.First.Width, read.First.Height)]))], Unspaced: true));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                or System.Runtime.InteropServices.COMException or OnnxRuntimeException)
            {
                pages.Add(new(path, error.Message, []));
            }
        }
        Console.Out.Write(JsonSerializer.Serialize(pages));
        return 0;
    }

    // The picture's pixels as blue, green, red bytes, a see-through pixel over white.
    private static async Task<Picture> LoadAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight, new BitmapTransform(),
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        byte[] bgra = data.DetachPixelData();
        int width = (int)decoder.PixelWidth, height = (int)decoder.PixelHeight;
        var bgr = new byte[width * height * 3];
        for (int i = 0, o = 0; i < bgra.Length; i += 4)
        {
            int alpha = bgra[i + 3];
            for (int c = 0; c < 3; c++) bgr[o++] = (byte)((bgra[i + c] * alpha + 255 * (255 - alpha) + 127) / 255);
        }
        return new(bgr, width, height);
    }

    // The area of the picture made wide x high (between pixels: the weighted mean of the four around, as OpenCV's
    // linear resize), each value as the models take it (-1 to 1), written into plane 3n.. of a batch of planes
    // planeWidth x high.
    private static void Resize(Picture picture, Box area, int wide, int high, float[] target, int n, int planeWidth)
    {
        double stepX = (double)area.Width / wide, stepY = (double)area.Height / high;
        for (int y = 0; y < high; y++)
        {
            double sourceY = Math.Clamp((y + 0.5) * stepY - 0.5, 0, area.Height - 1);
            int y0 = (int)sourceY, y1 = Math.Min(y0 + 1, area.Height - 1);
            float fy = (float)(sourceY - y0);
            int row0 = ((area.Y + y0) * picture.Width + area.X) * 3, row1 = ((area.Y + y1) * picture.Width + area.X) * 3;
            for (int x = 0; x < wide; x++)
            {
                double sourceX = Math.Clamp((x + 0.5) * stepX - 0.5, 0, area.Width - 1);
                int x0 = (int)sourceX, x1 = Math.Min(x0 + 1, area.Width - 1);
                float fx = (float)(sourceX - x0);
                for (int c = 0; c < 3; c++)
                {
                    float top = picture.Bgr[row0 + x0 * 3 + c] * (1 - fx) + picture.Bgr[row0 + x1 * 3 + c] * fx;
                    float bottom = picture.Bgr[row1 + x0 * 3 + c] * (1 - fx) + picture.Bgr[row1 + x1 * 3 + c] * fx;
                    target[((n * 3 + c) * high + y) * planeWidth + x] = (top * (1 - fy) + bottom * fy) / 127.5f - 1;
                }
            }
        }
    }

    private static float[] Run(InferenceSession session, float[] input, int[] shape, out int[] outputShape)
    {
        using var results = session.Run([NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.First(), new DenseTensor<float>(input, shape))]);
        var output = results[0].AsTensor<float>();
        outputShape = output.Dimensions.ToArray();
        return output.ToArray();
    }

    // The text boxes: the picture, its shorter side made 736 or more and both sides multiples of 32, gives a map of
    // how surely each pixel is text; each patch of sure pixels is a box, widened as the model was trained to shrink it.
    private static List<Box> Detect(InferenceSession detector, Picture picture)
    {
        int least = Math.Min(picture.Width, picture.Height);
        double ratio = least < DetLeastSide ? (double)DetLeastSide / least : 1;
        int wide = (int)(Math.Round((int)(picture.Width * ratio) / 32.0) * 32), high = (int)(Math.Round((int)(picture.Height * ratio) / 32.0) * 32);
        if (wide <= 0 || high <= 0) return [];
        var input = new float[3 * wide * high];
        Resize(picture, new(0, 0, picture.Width, picture.Height), wide, high, input, 0, wide);
        float[] map = Run(detector, input, [1, 3, high, wide], out _);

        // Sure pixels, each spread to its right and lower neighbours (a 2 x 2 dilation).
        var sure = new bool[wide * high];
        for (int y = 0; y < high; y++)
            for (int x = 0; x < wide; x++)
                sure[y * wide + x] = map[y * wide + x] > MapThreshold || x > 0 && map[y * wide + x - 1] > MapThreshold
                    || y > 0 && (map[(y - 1) * wide + x] > MapThreshold || x > 0 && map[(y - 1) * wide + x - 1] > MapThreshold);

        var boxes = new List<Box>();
        var pending = new Stack<int>();
        for (int start = 0; start < sure.Length; start++)
        {
            if (!sure[start]) continue;
            // One patch (pixels touching by a side or a corner) and the rectangle around it.
            int left = wide, right = 0, top = high, bottom = 0;
            sure[start] = false;
            pending.Push(start);
            while (pending.Count > 0)
            {
                int at = pending.Pop(), x = at % wide, y = at / wide;
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= wide || ny >= high || !sure[ny * wide + nx]) continue;
                        sure[ny * wide + nx] = false;
                        pending.Push(ny * wide + nx);
                    }
            }
            int boxWide = right - left, boxHigh = bottom - top;
            if (Math.Min(boxWide, boxHigh) < 3) continue;
            double sum = 0;
            for (int y = top; y <= bottom; y++) for (int x = left; x <= right; x++) sum += map[y * wide + x];
            if (sum / ((boxWide + 1) * (boxHigh + 1)) < BoxThreshold) continue;
            double grow = boxWide * (double)boxHigh * Unclip / (2 * (boxWide + boxHigh));
            if (Math.Min(boxWide, boxHigh) + 2 * grow < 5) continue;
            // In the picture's own pixels.
            int x0 = Scale(left - grow, wide, picture.Width), x1 = Scale(right + grow, wide, picture.Width);
            int y0 = Scale(top - grow, high, picture.Height), y1 = Scale(bottom + grow, high, picture.Height);
            if (x1 > x0 && y1 > y0) boxes.Add(new(x0, y0, x1 - x0, y1 - y0));
        }
        return boxes;
    }

    private static int Scale(double value, int from, int to) => (int)Math.Clamp(Math.Round(value / from * to), 0, to);

    // What each box says ("" when the recognizer is not sure of it). The boxes are read six at a time, the narrowest
    // first, each batch as wide as its widest box (48 high, 320 wide at least), a narrower box filled out with grey.
    private static string[] Recognize(InferenceSession recognizer, string[] letters, Picture picture, List<Box> boxes)
    {
        var texts = new string[boxes.Count];
        int[] order = [.. Enumerable.Range(0, boxes.Count).OrderBy(i => (double)boxes[i].Width / boxes[i].Height)];
        for (int from = 0; from < order.Length; from += RecBatch)
        {
            int[] batch = order[from..Math.Min(order.Length, from + RecBatch)];
            double widest = Math.Max((double)RecWidth / RecHeight, batch.Max(i => (double)boxes[i].Width / boxes[i].Height));
            int wide = (int)(RecHeight * widest);
            var input = new float[batch.Length * 3 * RecHeight * wide];
            for (int n = 0; n < batch.Length; n++)
            {
                var box = boxes[batch[n]];
                Resize(picture, box, Math.Min(wide, (int)Math.Ceiling(RecHeight * (double)box.Width / box.Height)), RecHeight, input, n, wide);
            }
            float[] scores = Run(recognizer, input, [batch.Length, 3, RecHeight, wide], out int[] shape);
            int steps = shape[1], classes = shape[2];
            if (classes != letters.Length) throw new InvalidDataException($"The recognizer tells {classes} letters, its list has {letters.Length}.");
            for (int n = 0; n < batch.Length; n++)
            {
                // At each step the likeliest letter; a letter kept on over steps is one letter, class 0 is none.
                var text = new System.Text.StringBuilder();
                double sure = 0;
                int kept = 0, previous = -1;
                for (int t = 0; t < steps; t++)
                {
                    var step = scores.AsSpan((n * steps + t) * classes, classes);
                    int best = 0;
                    for (int c = 1; c < classes; c++) if (step[c] > step[best]) best = c;
                    if (best != previous && best != 0) { text.Append(letters[best]); sure += step[best]; kept++; }
                    previous = best;
                }
                texts[batch[n]] = kept > 0 && sure / kept >= TextScore ? text.ToString().Trim() : "";
            }
        }
        return texts;
    }
}
