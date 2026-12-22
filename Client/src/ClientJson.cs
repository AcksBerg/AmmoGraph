using System.Globalization;
using System.IO;
using System.Threading;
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

        internal static T Read<T>(string text, int depth, CancellationToken cancellation = default)
        {
            using (var input = new StringReader(text))
                return Read<T>(input, depth, cancellation);
        }

        internal static T Read<T>(TextReader input, int depth, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            using (var reader = new JsonTextReader(new CancellableReader(input, cancellation)))
            {
                var result = Create(depth).Deserialize<T>(reader);
                cancellation.ThrowIfCancellationRequested();
                return result;
            }
        }

        sealed class CancellableReader : TextReader
        {
            readonly TextReader source;
            readonly CancellationToken cancellation;

            internal CancellableReader(TextReader source, CancellationToken cancellation)
            {
                this.source = source;
                this.cancellation = cancellation;
            }

            public override int Read(char[] buffer, int index, int count)
            {
                cancellation.ThrowIfCancellationRequested();
                return source.Read(buffer, index, System.Math.Min(count, 4096));
            }
        }

        internal static string Write(object value, JsonConverter converter = null)
        {
            using (var output = new StringWriter(CultureInfo.InvariantCulture))
            using (var writer = new JsonTextWriter(output))
            {
                var serializer = Create();
                if (converter != null) serializer.Converters.Add(converter);
                serializer.Serialize(writer, value);
                writer.Flush();
                return output.ToString();
            }
        }
    }
}
