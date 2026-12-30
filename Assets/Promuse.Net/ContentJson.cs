#nullable enable
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Promuse.Contracts.Content;

namespace Promuse.Net
{
    /// <summary>
    /// 清单的读写 / A content manifest as a file: how the editor writes it and how the game reads it, in one
    /// place so neither can drift. The same camelCase the server speaks, on one line and in UTF-8 without a
    /// byte order mark, because the file is known by the hash of its bytes.
    /// </summary>
    public static class ContentJson
    {
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            DateParseHandling = DateParseHandling.DateTimeOffset,
            DateTimeZoneHandling = DateTimeZoneHandling.Utc,
            Formatting = Formatting.None,
        };

        public static byte[] Write(ContentManifest manifest) =>
            new UTF8Encoding(false).GetBytes(JsonConvert.SerializeObject(manifest, Json));

        /// <summary>The manifest, or null when the bytes are not one. Whether it is well formed is <see cref="ContentRules"/>.</summary>
        public static ContentManifest? Read(byte[]? utf8)
        {
            if (utf8 == null || utf8.Length == 0) return null;

            try
            {
                return JsonConvert.DeserializeObject<ContentManifest>(Encoding.UTF8.GetString(utf8), Json);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
