using System;
using System.IO;
using System.Text.Json;

namespace UnityEngine
{
    public static class Debug
    {
        public static void LogWarning(object message) { }
    }

    public static class SystemInfo
    {
        public static string deviceUniqueIdentifier => "test-device";
    }

    public static class Application
    {
        public static string identifier => "ir.cloudfort.test";
        public static string productName => "Test";
        public static string persistentDataPath { get; } = Path.Combine(Path.GetTempPath(), "top-" + Guid.NewGuid().ToString("N"));
    }

    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };

        public static T FromJson<T>(string json)
        {
            var value = JsonSerializer.Deserialize<T>(json, Options);
            // Unity never leaves a serializable class field null.
            foreach (var field in typeof(T).GetFields())
            {
                if (field.FieldType.IsClass && field.FieldType.Namespace == "Cloudfort.Top" && field.GetValue(value) == null)
                {
                    field.SetValue(value, Activator.CreateInstance(field.FieldType));
                }
            }
            return value;
        }
    }
}

namespace UnityEngine.Networking
{
    public static class UnityWebRequest
    {
        public const string kHttpVerbGET = "GET";
        public const string kHttpVerbPOST = "POST";
        public const string kHttpVerbPUT = "PUT";
        public const string kHttpVerbDELETE = "DELETE";
    }
}
