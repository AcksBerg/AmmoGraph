using System.Globalization;
using System.IO;
using Newtonsoft.Json;

namespace AmmoGraph.Client
{
    internal static class ClientJson
    {
        // EFT sets JsonConvert.DefaultSettings to include game-specific converters.
        // Our value contracts use ordinary JSON and must not invoke those converters.
        internal static JsonSerializer Create(int depth = 64) => JsonSerializer.Create(new JsonSerializerSettings
        {
            Culture = CultureInfo.InvariantCulture,
            TypeNameHandling = TypeNameHandling.None,
            DateParseHandling = DateParseHandling.None,
            CheckAdditionalContent = true,
            MaxDepth = depth
        });

        internal static T Read<T>(string text, int depth)
        {
            using (var input = new StringReader(text))
            using (var reader = new JsonTextReader(input))
                return Create(depth).Deserialize<T>(reader);
        }

        internal static string Write(object value)
        {
            using (var output = new StringWriter(CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(output))
            {
                Create().Serialize(writer, value);
                writer.Flush();
                return output.ToString();
            }
        }
    }
}
