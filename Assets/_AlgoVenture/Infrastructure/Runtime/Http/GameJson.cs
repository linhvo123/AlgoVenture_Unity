using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;

namespace AlgoVenture.Infrastructure.Http
{
    internal static class GameJson
    {
        internal static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver(),
            NullValueHandling = NullValueHandling.Ignore
        };
    }
}
