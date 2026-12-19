using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Net.Http.Headers;
using MongoDB.Bson;
using MongoDB.Driver;

// Adaptador HTTP de Meta. El chatbot comparte un enlace público al portal.
public sealed class ChatbotWhatsApp(IConfiguration config, IHttpClientFactory http, IMongoDatabase mongo)
{
    private string? Valor(string nombre) => config[$"WhatsApp:{nombre}"];
    private bool Habilitado => new[] { "IdNumero", "TokenAcceso", "SecretoApp", "TokenVerificacion", "VersionGraph" }
        .All(c => !string.IsNullOrWhiteSpace(Valor(c))) && Uri.TryCreate(Valor("UrlPortal"),UriKind.Absolute,out var url) && url.Scheme == "https";
    public IResult Verificar(IQueryCollection query) =>
        Habilitado && query["hub.mode"] == "subscribe" && Iguales(query["hub.verify_token"].ToString(),Valor("TokenVerificacion")!)
            ? Results.Text(query["hub.challenge"].ToString()) : Results.StatusCode(403);

    public async Task<IResult> RecibirAsync(HttpRequest request,CancellationToken ct)
    {
        if (!Habilitado) return Results.StatusCode(503);
        using var datos = new MemoryStream();
        var buffer = new byte[8192];
        int cantidad;
        while ((cantidad=await request.Body.ReadAsync(buffer,ct))>0)
        {
            if (datos.Length+cantidad>1024*1024) return Results.StatusCode(413);
            await datos.WriteAsync(buffer.AsMemory(0,cantidad),ct);
        }
        var cuerpo=datos.ToArray();
        var firma="sha256="+Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Valor("SecretoApp")!),cuerpo));
        if (!Iguales(firma,request.Headers["X-Hub-Signature-256"].ToString())) return Results.Unauthorized();
        using var json=JsonDocument.Parse(cuerpo);
        if (!json.RootElement.TryGetProperty("entry",out var entradas)) return Results.Ok();
        var entregas=mongo.GetCollection<BsonDocument>("whatsapp_entregas");
        foreach (var entrada in entradas.EnumerateArray())
        foreach (var cambio in entrada.GetProperty("changes").EnumerateArray())
        {
            var valor=cambio.GetProperty("value");
            if (!valor.TryGetProperty("messages",out var mensajes) ||
                valor.GetProperty("metadata").GetProperty("phone_number_id").GetString()!=Valor("IdNumero")) continue;
            foreach (var mensaje in mensajes.EnumerateArray())
            {
                var id=mensaje.GetProperty("id").GetString()!;
                var destino=mensaje.GetProperty("from").GetString()!;
                var ahora=DateTime.UtcNow;
                var filtro=Builders<BsonDocument>.Filter;
                var actual=await entregas.Find(filtro.Eq("_id",id)).FirstOrDefaultAsync(ct);
                if (actual is not null && actual["enviado"].AsBoolean) continue;
                if (actual is not null && actual["hasta"].ToUniversalTime()>ahora) return Results.StatusCode(503);
                try
                {
                    var reserva=await entregas.UpdateOneAsync(filtro.Eq("_id",id) & filtro.Eq("enviado",false) & filtro.Lte("hasta",ahora),
                        Builders<BsonDocument>.Update.Set("hasta",ahora.AddMinutes(2)).SetOnInsert("enviado",false),
                        new UpdateOptions { IsUpsert=true },ct);
                    if (reserva.ModifiedCount==0 && reserva.UpsertedId is null) return Results.StatusCode(503);
                }
                catch (MongoWriteException e) when (e.WriteError.Category==ServerErrorCategory.DuplicateKey) { return Results.StatusCode(503); }
                using var peticion=new HttpRequestMessage(HttpMethod.Post,$"https://graph.facebook.com/{Valor("VersionGraph")}/{Valor("IdNumero")}/messages");
                peticion.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Valor("TokenAcceso"));
                peticion.Content=JsonContent.Create(new { messaging_product="whatsapp",to=destino,type="text",
                    text=new { body=$"Hola. Para consultar tus días disponibles y solicitar vacaciones de Agromar, entra en {Valor("UrlPortal")} con tu correo corporativo." } });
                using var respuesta=await http.CreateClient().SendAsync(peticion,ct);
                if (!respuesta.IsSuccessStatusCode)
                {
                    await entregas.UpdateOneAsync(filtro.Eq("_id",id),Builders<BsonDocument>.Update.Set("hasta",DateTime.UtcNow),cancellationToken:ct);
                    return Results.StatusCode(503);
                }
                await entregas.UpdateOneAsync(filtro.Eq("_id",id),Builders<BsonDocument>.Update.Set("enviado",true),cancellationToken:ct);
            }
        }
        return Results.Ok();
    }
    private static bool Iguales(string a,string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a),Encoding.UTF8.GetBytes(b));
}
