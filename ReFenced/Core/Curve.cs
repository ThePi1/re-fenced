namespace ReFenced.Core;

/// <summary>Reads anchored config values: linear between keys, flat beyond the first and last key.</summary>
public static class Curve
{
    public static double At(IReadOnlyDictionary<double, double> anchors, double x)
    {
        if (anchors.Count == 0)
        {
            return 0;
        }

        var keys = anchors.Keys.OrderBy(k => k).ToArray();
        if (x <= keys[0])
        {
            return anchors[keys[0]];
        }

        if (x >= keys[^1])
        {
            return anchors[keys[^1]];
        }

        for (var i = 1; i < keys.Length; i++)
        {
            if (x > keys[i])
            {
                continue;
            }

            var (x0, x1) = (keys[i - 1], keys[i]);
            var t = (x - x0) / (x1 - x0);
            return anchors[x0] + (anchors[x1] - anchors[x0]) * t;
        }

        return anchors[keys[^1]];
    }

    /// <summary>Same for anchored arrays, element by element (the tier odds).</summary>
    public static double[] At(IReadOnlyDictionary<double, double[]> anchors, double x)
    {
        var width = anchors.Values.First().Length;
        var result = new double[width];
        for (var i = 0; i < width; i++)
        {
            var index = i;
            result[i] = At(anchors.ToDictionary(kv => kv.Key, kv => kv.Value[index]), x);
        }

        return result;
    }

    /// <summary>The value of the highest key at or below x (the sales buckets).</summary>
    public static double Step(IReadOnlyDictionary<double, double> steps, double x)
    {
        var result = 0d;
        foreach (var key in steps.Keys.OrderBy(k => k))
        {
            if (x >= key)
            {
                result = steps[key];
            }
        }

        return result;
    }
}
