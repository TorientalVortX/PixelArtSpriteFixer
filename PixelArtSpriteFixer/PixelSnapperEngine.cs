using System.Drawing;
using System.Drawing.Imaging;

namespace PixelArtSpriteFixer;

public static class PixelSnapperEngine
{

    public static Bitmap Process(Bitmap input, Config config)
    {
        ValidateDimensions(input.Width, input.Height);

        Bitmap source = EnsureArgb32(input);

        Bitmap quantized = QuantizeImage(source, config);
        var (profileX, profileY) = ComputeProfiles(quantized);

        double? stepXOpt = EstimateStepSize(profileX, config);
        double? stepYOpt = EstimateStepSize(profileY, config);
        var (stepX, stepY) = ResolveStepSizes(stepXOpt, stepYOpt, quantized.Width, quantized.Height, config);

        int[] rawColCuts = Walk(profileX, stepX, quantized.Width, config);
        int[] rawRowCuts = Walk(profileY, stepY, quantized.Height, config);

        int[] colCuts, rowCuts;

        if (config.TargetWidth > 0 && config.TargetHeight > 0)
        {
            colCuts = GenerateFixedCuts(profileX, quantized.Width, config.TargetWidth, config);
            rowCuts = GenerateFixedCuts(profileY, quantized.Height, config.TargetHeight, config);
        }
        else if (config.TargetWidth > 0)
        {
            colCuts = GenerateFixedCuts(profileX, quantized.Width, config.TargetWidth, config);
            double cellSize = (double)quantized.Width / config.TargetWidth;
            int derivedRows = Math.Max(1, (int)Math.Round(quantized.Height / cellSize));
            rowCuts = GenerateFixedCuts(profileY, quantized.Height, derivedRows, config);
        }
        else if (config.TargetHeight > 0)
        {
            rowCuts = GenerateFixedCuts(profileY, quantized.Height, config.TargetHeight, config);
            double cellSize = (double)quantized.Height / config.TargetHeight;
            int derivedCols = Math.Max(1, (int)Math.Round(quantized.Width / cellSize));
            colCuts = GenerateFixedCuts(profileX, quantized.Width, derivedCols, config);
        }
        else
        {
            (colCuts, rowCuts) = StabilizeBothAxes(
                profileX, profileY, rawColCuts, rawRowCuts,
                quantized.Width, quantized.Height, config);
        }

        Bitmap result = Resample(quantized, colCuts, rowCuts);

        if (source != input) source.Dispose();
        quantized.Dispose();

        return result;
    }

    private static void ValidateDimensions(int width, int height)
    {
        if (width == 0 || height == 0)
            throw new ArgumentException("Image dimensions cannot be zero.");
        if (width > 10000 || height > 10000)
            throw new ArgumentException("Image dimensions too large (max 10000Ãƒâ€”10000).");
    }

    private static Bitmap EnsureArgb32(Bitmap bmp)
    {
        if (bmp.PixelFormat == PixelFormat.Format32bppArgb) return bmp;
        var converted = new Bitmap(bmp.Width, bmp.Height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(converted);
        g.DrawImage(bmp, 0, 0, bmp.Width, bmp.Height);
        return converted;
    }

    private static Bitmap QuantizeImage(Bitmap img, Config config)
    {
        if (config.KColors <= 0)
            throw new ArgumentException("Number of colors must be greater than 0.");

        int w = img.Width, h = img.Height;
        var fb = new FastBitmap(img);
        fb.Lock();

        var opaquePixels = new List<float[]>();
        var allPixels = new (byte R, byte G, byte B, byte A)[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var p = fb.GetPixel(x, y);
                allPixels[y * w + x] = p;
                if (p.A > 0)
                    opaquePixels.Add(new[] { (float)p.R, (float)p.G, (float)p.B });
            }
        }
        fb.Unlock();
        fb.Dispose();

        int nPixels = opaquePixels.Count;
        if (nPixels == 0) return (Bitmap)img.Clone();

        int k = Math.Min(config.KColors, nPixels);
        var rng = new SeededRandom(config.KSeed);

        var centroids = new float[k][];
        int firstIdx = rng.Next(nPixels);
        centroids[0] = (float[])opaquePixels[firstIdx].Clone();

        float[] distances = new float[nPixels];
        Array.Fill(distances, float.MaxValue);

        for (int ci = 1; ci < k; ci++)
        {
            float[] lastC = centroids[ci - 1];
            double sumSqDist = 0.0;

            for (int i = 0; i < nPixels; i++)
            {
                float dSq = DistSq(opaquePixels[i], lastC);
                if (dSq < distances[i]) distances[i] = dSq;
                sumSqDist += distances[i];
            }

            if (sumSqDist <= 0.0)
            {
                centroids[ci] = (float[])opaquePixels[rng.Next(nPixels)].Clone();
            }
            else
            {
                double r = rng.NextDouble() * sumSqDist;
                double cumulative = 0.0;
                int chosen = nPixels - 1;
                for (int i = 0; i < nPixels; i++)
                {
                    cumulative += distances[i];
                    if (cumulative >= r) { chosen = i; break; }
                }
                centroids[ci] = (float[])opaquePixels[chosen].Clone();
            }
        }

        var prevCentroids = new float[k][];
        for (int i = 0; i < k; i++) prevCentroids[i] = (float[])centroids[i].Clone();

        for (int iteration = 0; iteration < config.MaxKMeansIterations; iteration++)
        {
            var sums = new double[k][];
            var counts = new int[k];
            for (int i = 0; i < k; i++) sums[i] = new double[3];

            foreach (var p in opaquePixels)
            {
                float minDist = float.MaxValue;
                int bestK = 0;
                for (int i = 0; i < k; i++)
                {
                    float d = DistSq(p, centroids[i]);
                    if (d < minDist) { minDist = d; bestK = i; }
                }
                sums[bestK][0] += p[0];
                sums[bestK][1] += p[1];
                sums[bestK][2] += p[2];
                counts[bestK]++;
            }

            for (int i = 0; i < k; i++)
            {
                if (counts[i] > 0)
                {
                    centroids[i] = new[]
                    {
                        (float)(sums[i][0] / counts[i]),
                        (float)(sums[i][1] / counts[i]),
                        (float)(sums[i][2] / counts[i])
                    };
                }
            }

            if (iteration > 0)
            {
                float maxMovement = 0f;
                for (int i = 0; i < k; i++)
                {
                    float movement = DistSq(centroids[i], prevCentroids[i]);
                    if (movement > maxMovement) maxMovement = movement;
                }
                if (maxMovement < 0.01f) break;
            }

            for (int i = 0; i < k; i++) prevCentroids[i] = (float[])centroids[i].Clone();
        }

        var result = new FastBitmap(w, h);
        result.Lock();
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                var px = allPixels[y * w + x];
                if (px.A == 0)
                {
                    result.SetPixel(x, y, px.R, px.G, px.B, px.A);
                    continue;
                }

                float[] pf = { px.R, px.G, px.B };
                float minDist = float.MaxValue;
                byte bestR = px.R, bestG = px.G, bestB = px.B;

                foreach (var c in centroids)
                {
                    float d = DistSq(pf, c);
                    if (d < minDist)
                    {
                        minDist = d;
                        bestR = (byte)Math.Round(c[0]);
                        bestG = (byte)Math.Round(c[1]);
                        bestB = (byte)Math.Round(c[2]);
                    }
                }
                result.SetPixel(x, y, bestR, bestG, bestB, px.A);
            }
        }
        result.Unlock();
        return result.GetBitmap();
    }

    private static float DistSq(float[] p, float[] c)
    {
        float dr = p[0] - c[0], dg = p[1] - c[1], db = p[2] - c[2];
        return dr * dr + dg * dg + db * db;
    }

    private static (double[] profileX, double[] profileY) ComputeProfiles(Bitmap img)
    {
        int w = img.Width, h = img.Height;
        if (w < 3 || h < 3)
            throw new ArgumentException("Image too small (minimum 3Ãƒâ€”3).");

        var fb = new FastBitmap(img);
        fb.Lock();

        double Gray(int x, int y)
        {
            var p = fb.GetPixel(x, y);
            if (p.A == 0) return 0.0;
            return 0.299 * p.R + 0.587 * p.G + 0.114 * p.B;
        }

        double[] colProj = new double[w];
        double[] rowProj = new double[h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 1; x < w - 1; x++)
            {
                double left = Gray(x - 1, y);
                double right = Gray(x + 1, y);
                colProj[x] += Math.Abs(right - left);
            }
        }

        for (int x = 0; x < w; x++)
        {
            for (int y = 1; y < h - 1; y++)
            {
                double top = Gray(x, y - 1);
                double bottom = Gray(x, y + 1);
                rowProj[y] += Math.Abs(bottom - top);
            }
        }

        fb.Unlock();
        fb.Dispose();
        return (colProj, rowProj);
    }

    private static double? EstimateStepSize(double[] profile, Config config)
    {
        if (profile.Length == 0) return null;

        double maxVal = profile.Max();
        if (maxVal == 0.0) return null;

        double threshold = maxVal * config.PeakThresholdMultiplier;

        var peaks = new List<int>();
        for (int i = 1; i < profile.Length - 1; i++)
        {
            if (profile[i] > threshold && profile[i] > profile[i - 1] && profile[i] > profile[i + 1])
                peaks.Add(i);
        }

        if (peaks.Count < 2) return null;

        var cleanPeaks = new List<int> { peaks[0] };
        for (int i = 1; i < peaks.Count; i++)
        {
            if (peaks[i] - cleanPeaks[^1] > config.PeakDistanceFilter - 1)
                cleanPeaks.Add(peaks[i]);
        }

        if (cleanPeaks.Count < 2) return null;

        var diffs = new List<double>();
        for (int i = 1; i < cleanPeaks.Count; i++)
            diffs.Add(cleanPeaks[i] - cleanPeaks[i - 1]);

        diffs.Sort();
        return diffs[diffs.Count / 2];
    }

    private static (double stepX, double stepY) ResolveStepSizes(
        double? stepXOpt, double? stepYOpt, int width, int height, Config config)
    {
        if (stepXOpt.HasValue && stepYOpt.HasValue)
        {
            double sx = stepXOpt.Value, sy = stepYOpt.Value;
            double ratio = sx > sy ? sx / sy : sy / sx;
            if (ratio > config.MaxStepRatio)
            {
                double smaller = Math.Min(sx, sy);
                return (smaller, smaller);
            }
            double avg = (sx + sy) / 2.0;
            return (avg, avg);
        }
        if (stepXOpt.HasValue) return (stepXOpt.Value, stepXOpt.Value);
        if (stepYOpt.HasValue) return (stepYOpt.Value, stepYOpt.Value);

        double fallback = Math.Max((double)Math.Min(width, height) / config.FallbackTargetSegments, 1.0);
        return (fallback, fallback);
    }

    private static int[] Walk(double[] profile, double stepSize, int limit, Config config)
    {
        if (profile.Length == 0)
            throw new InvalidOperationException("Cannot walk on empty profile.");

        var cuts = new List<int> { 0 };
        double currentPos = 0.0;
        double searchWindow = Math.Max(stepSize * config.WalkerSearchWindowRatio, config.WalkerMinSearchWindow);
        double meanVal = profile.Average();

        while (currentPos < limit)
        {
            double target = currentPos + stepSize;
            if (target >= limit)
            {
                cuts.Add(limit);
                break;
            }

            int startSearch = Math.Max((int)(target - searchWindow), (int)(currentPos + 1.0));
            int endSearch = Math.Min((int)(target + searchWindow), limit);

            if (endSearch <= startSearch)
            {
                currentPos = target;
                continue;
            }

            double maxV = -1.0;
            int maxIdx = startSearch;
            for (int i = startSearch; i < endSearch; i++)
            {
                if (profile[i] > maxV) { maxV = profile[i]; maxIdx = i; }
            }

            if (maxV > meanVal * config.WalkerStrengthThreshold)
            {
                cuts.Add(maxIdx);
                currentPos = maxIdx;
            }
            else
            {
                cuts.Add((int)target);
                currentPos = target;
            }
        }
        return cuts.ToArray();
    }

    private static (int[] colCuts, int[] rowCuts) StabilizeBothAxes(
        double[] profileX, double[] profileY,
        int[] rawColCuts, int[] rawRowCuts,
        int width, int height, Config config)
    {
        int[] colCutsPass1 = StabilizeCuts(profileX, rawColCuts, width, rawRowCuts, height, config);
        int[] rowCutsPass1 = StabilizeCuts(profileY, rawRowCuts, height, rawColCuts, width, config);

        int colCells = Math.Max(colCutsPass1.Length - 1, 1);
        int rowCells = Math.Max(rowCutsPass1.Length - 1, 1);
        double colStep = (double)width / colCells;
        double rowStep = (double)height / rowCells;

        double stepRatio = colStep > rowStep ? colStep / rowStep : rowStep / colStep;

        if (stepRatio > config.MaxStepRatio)
        {
            double targetStep = Math.Min(colStep, rowStep);

            int[] finalCol = colStep > targetStep * 1.2
                ? SnapUniformCuts(profileX, width, targetStep, config, config.MinCutsPerAxis)
                : colCutsPass1;

            int[] finalRow = rowStep > targetStep * 1.2
                ? SnapUniformCuts(profileY, height, targetStep, config, config.MinCutsPerAxis)
                : rowCutsPass1;

            return (finalCol, finalRow);
        }
        return (colCutsPass1, rowCutsPass1);
    }

    private static int[] StabilizeCuts(
        double[] profile, int[] cuts, int limit,
        int[] siblingCuts, int siblingLimit, Config config)
    {
        if (limit == 0) return new[] { 0 };

        cuts = SanitizeCuts(cuts, limit);
        int minRequired = Math.Min(Math.Max(config.MinCutsPerAxis, 2), limit + 1);
        int axisCells = Math.Max(cuts.Length - 1, 0);
        int siblingCells = Math.Max(siblingCuts.Length - 1, 0);
        bool siblingHasGrid = siblingLimit > 0 && siblingCells >= Math.Max(minRequired - 1, 0) && siblingCells > 0;

        bool stepsSkewed = siblingHasGrid && axisCells > 0 && IsSkewed(limit, axisCells, siblingLimit, siblingCells, config);

        bool hasEnough = cuts.Length >= minRequired;

        if (hasEnough && !stepsSkewed) return cuts;

        double targetStep;
        if (siblingHasGrid)
            targetStep = (double)siblingLimit / siblingCells;
        else if (config.FallbackTargetSegments > 1)
            targetStep = (double)limit / config.FallbackTargetSegments;
        else if (axisCells > 0)
            targetStep = (double)limit / axisCells;
        else
            targetStep = limit;

        if (!double.IsFinite(targetStep) || targetStep <= 0.0) targetStep = 1.0;

        return SnapUniformCuts(profile, limit, targetStep, config, minRequired);
    }

    private static bool IsSkewed(int limit, int axisCells, int siblingLimit, int siblingCells, Config config)
    {
        double axisStep = (double)limit / axisCells;
        double siblingStep = (double)siblingLimit / siblingCells;
        double ratio = axisStep / siblingStep;
        return ratio > config.MaxStepRatio || ratio < 1.0 / config.MaxStepRatio;
    }

    private static int[] SanitizeCuts(int[] cuts, int limit)
    {
        if (limit == 0) return new[] { 0 };

        var set = new SortedSet<int>();
        foreach (int c in cuts)
            set.Add(Math.Min(c, limit));

        if (!set.Contains(0)) set.Add(0);
        if (!set.Contains(limit)) set.Add(limit);

        return set.ToArray();
    }

    private static int[] SnapUniformCuts(
        double[] profile, int limit, double targetStep, Config config, int minRequired)
    {
        if (limit == 0) return new[] { 0 };
        if (limit == 1) return new[] { 0, 1 };

        int desiredCells = double.IsFinite(targetStep) && targetStep > 0.0
            ? (int)Math.Round((double)limit / targetStep)
            : 0;
        desiredCells = Math.Min(Math.Max(Math.Max(desiredCells, Math.Max(minRequired - 1, 0)), 1), limit);

        double cellWidth = (double)limit / desiredCells;
        double searchWindow = Math.Max(cellWidth * config.WalkerSearchWindowRatio, config.WalkerMinSearchWindow);
        double meanVal = profile.Length == 0 ? 0.0 : profile.Average();

        var cuts = new List<int> { 0 };
        for (int idx = 1; idx < desiredCells; idx++)
        {
            double target = cellWidth * idx;
            int prev = cuts[^1];
            if (prev + 1 >= limit) break;

            int start = Math.Max(Math.Max((int)Math.Floor(target - searchWindow), prev + 1), 0);
            int end = Math.Min((int)Math.Ceiling(target + searchWindow), limit - 1);
            if (end < start) { start = prev + 1; end = start; }

            int bestIdx = Math.Min(start, profile.Length - 1);
            double bestVal = -1.0;
            for (int i = start; i <= Math.Min(end, profile.Length - 1); i++)
            {
                double v = i < profile.Length ? profile[i] : 0.0;
                if (v > bestVal) { bestVal = v; bestIdx = i; }
            }

            double strengthThreshold = meanVal * config.WalkerStrengthThreshold;
            if (bestVal < strengthThreshold)
            {
                int fallbackIdx = (int)Math.Round(target);
                if (fallbackIdx <= prev) fallbackIdx = prev + 1;
                if (fallbackIdx >= limit) fallbackIdx = Math.Max(limit - 1, prev + 1);
                bestIdx = fallbackIdx;
            }
            cuts.Add(bestIdx);
        }
        if (cuts[^1] != limit) cuts.Add(limit);
        return SanitizeCuts(cuts.ToArray(), limit);
    }

    private static int[] GenerateFixedCuts(double[] profile, int limit, int cellCount, Config config)
    {
        if (limit == 0) return new[] { 0 };
        if (cellCount <= 0) cellCount = 1;
        cellCount = Math.Min(cellCount, limit);

        double cellWidth = (double)limit / cellCount;
        double searchWindow = Math.Max(cellWidth * config.WalkerSearchWindowRatio, config.WalkerMinSearchWindow);
        double meanVal = profile.Length == 0 ? 0.0 : profile.Average();

        var cuts = new List<int>(cellCount + 1) { 0 };
        for (int idx = 1; idx < cellCount; idx++)
        {
            double target = cellWidth * idx;
            int prev = cuts[^1];
            if (prev + 1 >= limit) break;

            int start = Math.Max(Math.Max((int)Math.Floor(target - searchWindow), prev + 1), 0);
            int end = Math.Min((int)Math.Ceiling(target + searchWindow), limit - 1);
            if (end < start) { start = prev + 1; end = start; }

            int bestIdx = Math.Min(start, Math.Max(profile.Length - 1, 0));
            double bestVal = -1.0;
            for (int i = start; i <= Math.Min(end, profile.Length - 1); i++)
            {
                double v = profile[i];
                if (v > bestVal) { bestVal = v; bestIdx = i; }
            }

            if (bestVal < meanVal * config.WalkerStrengthThreshold)
            {
                int fallback = (int)Math.Round(target);
                if (fallback <= prev) fallback = prev + 1;
                if (fallback >= limit) fallback = Math.Max(limit - 1, prev + 1);
                bestIdx = fallback;
            }
            cuts.Add(bestIdx);
        }
        if (cuts[^1] != limit) cuts.Add(limit);
        return SanitizeCuts(cuts.ToArray(), limit);
    }

    private static Bitmap Resample(Bitmap img, int[] cols, int[] rows)
    {
        if (cols.Length < 2 || rows.Length < 2)
            throw new InvalidOperationException("Insufficient grid cuts for resampling.");

        int outW = cols.Length - 1;
        int outH = rows.Length - 1;

        var src = new FastBitmap(img);
        src.Lock();
        var dst = new FastBitmap(outW, outH);
        dst.Lock();

        for (int yi = 0; yi < outH; yi++)
        {
            int ys = rows[yi], ye = rows[yi + 1];
            for (int xi = 0; xi < outW; xi++)
            {
                int xs = cols[xi], xe = cols[xi + 1];
                if (xe <= xs || ye <= ys) continue;

                var counts = new Dictionary<uint, int>();
                for (int y = ys; y < ye; y++)
                {
                    for (int x = xs; x < xe; x++)
                    {
                        if (x < img.Width && y < img.Height)
                        {
                            var p = src.GetPixel(x, y);
                            uint key = ((uint)p.R << 24) | ((uint)p.G << 16) | ((uint)p.B << 8) | p.A;
                            counts.TryGetValue(key, out int cnt);
                            counts[key] = cnt + 1;
                        }
                    }
                }

                if (counts.Count > 0)
                {
                    uint bestKey = 0;
                    int bestCount = -1;
                    foreach (var kvp in counts)
                    {
                        if (kvp.Value > bestCount || (kvp.Value == bestCount && kvp.Key < bestKey))
                        {
                            bestCount = kvp.Value;
                            bestKey = kvp.Key;
                        }
                    }
                    byte r = (byte)(bestKey >> 24);
                    byte g = (byte)(bestKey >> 16);
                    byte b = (byte)(bestKey >> 8);
                    byte a = (byte)bestKey;
                    dst.SetPixel(xi, yi, r, g, b, a);
                }
            }
        }

        src.Unlock();
        src.Dispose();
        dst.Unlock();
        return dst.GetBitmap();
    }
}
