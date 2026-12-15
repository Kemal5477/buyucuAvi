using System;
using System.IO;
using System.Text.Json;

namespace UnityEngine
{
    public static class Application
    {
        private static string cachedDataPath;

        public static string dataPath
        {
            get
            {
                if (!string.IsNullOrEmpty(cachedDataPath)) return cachedDataPath;

                string dir = AppContext.BaseDirectory;
                for (int depth = 0; depth < 10 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(dir, "Assets");
                    if (Directory.Exists(candidate) && Directory.Exists(Path.Combine(candidate, "Resources", "AIModels")))
                    {
                        cachedDataPath = candidate;
                        return cachedDataPath;
                    }
                    DirectoryInfo parent = Directory.GetParent(dir);
                    dir = parent != null ? parent.FullName : null;
                }

                string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), "Assets");
                if (Directory.Exists(cwdCandidate))
                {
                    cachedDataPath = cwdCandidate;
                    return cachedDataPath;
                }

                return cwdCandidate;
            }
        }
    }

    public static class Debug
    {
        public static void Log(object message) { }
        public static void LogWarning(object message) { }
        public static void LogError(object message) { Console.Error.WriteLine("[UnityError] " + message); }
    }

    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions CompactOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = false
        };

        private static readonly JsonSerializerOptions PrettyOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true
        };

        public static string ToJson(object obj, bool prettyPrint = false)
        {
            return JsonSerializer.Serialize(obj, prettyPrint ? PrettyOptions : CompactOptions);
        }

        public static T FromJson<T>(string json)
        {
            return JsonSerializer.Deserialize<T>(json, CompactOptions);
        }
    }

    public static class Mathf
    {
        public static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static float Max(float a, float b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Abs(float f) => MathF.Abs(f);
        public static float Sqrt(float f) => MathF.Sqrt(f);
        public static float Exp(float power) => MathF.Exp(power);
        public static float Log(float f) => MathF.Log(f);
        public static float Pow(float f, float p) => MathF.Pow(f, p);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);
    }
}
