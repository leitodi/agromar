using System.Security.Claims;
using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Agromar.Aplicacion;
using Agromar.Dominio;
using Agromar.Infraestructura;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IMongoDatabase>(_ => new MongoClient(builder.Configuration["Mongo:Conexion"])
    .GetDatabase(builder.Configuration["Mongo:BaseDatos"]));
builder.Services.AddSingleton<RepositorioMongo>();
builder.Services.AddSingleton<IRepositorioEmpresa>(s => s.GetRequiredService<RepositorioMongo>());
builder.Services.AddDataProtection().SetApplicationName("Agromar")
    .PersistKeysToFileSystem(new DirectoryInfo(builder.Configuration["Agromar:RutaClaves"] ?? "claves"));
builder.Services.AddSingleton<ICuentasSeguras, CuentasSeguras>();
builder.Services.AddSingleton<Gestion>();
var proxyConfiable = builder.Configuration["Agromar:ProxyConfiable"];
if (!string.IsNullOrWhiteSpace(proxyConfiable))
{
    var direccionProxy = IPAddress.Parse(proxyConfiable);
    builder.Services.Configure<ForwardedHeadersOptions>(o =>
    {
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.ForwardLimit = 1;
        o.KnownProxies.Add(direccionProxy);
    });
}
builder.Services.AddHttpClient();
builder.Services.AddSingleton<ChatbotWhatsApp>();
builder.Services.AddAntiforgery(o =>
{
    o.HeaderName = "X-XSRF-TOKEN";
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o =>
{
    o.Cookie.Name = "Agromar.Sesion";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.ExpireTimeSpan = TimeSpan.FromHours(8);
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = async c =>
    {
        var id = c.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var actual = id is null ? null : await c.HttpContext.RequestServices.GetRequiredService<Gestion>().IdentificarAsync(id,c.HttpContext.RequestAborted);
        if (actual is null || actual.Version.ToString() != c.Principal?.FindFirstValue("version")) c.RejectPrincipal();
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("ingreso", c => RateLimitPartition.GetFixedWindowLimiter(c.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
});

var app = builder.Build();
if (!string.IsNullOrWhiteSpace(proxyConfiable)) app.UseForwardedHeaders();
var demostracion = builder.Configuration.GetValue<bool>("Agromar:Demostracion");
var accesoRapido = demostracion && app.Environment.IsDevelopment();
var correoAdmin = builder.Configuration["AGROMAR_ADMIN_EMAIL"] ?? (accesoRapido ? "rrhh@agromar.example" : null);
var claveAdmin = builder.Configuration["AGROMAR_ADMIN_PASSWORD"] ?? (accesoRapido ? "Agromar-Demo-2027!" : null);
var claveDemo = builder.Configuration["AGROMAR_DEMO_PASSWORD"] ?? (accesoRapido ? "Agromar-Demo-2027!" : null);
await app.Services.GetRequiredService<RepositorioMongo>().InicializarAsync(
    () => DatosIniciales.Crear(demostracion, correoAdmin, claveAdmin, claveDemo,
        app.Services.GetRequiredService<ICuentasSeguras>(), TimeProvider.System), CancellationToken.None);
app.Use(async (c, siguiente) =>
{
    try { await siguiente(); }
    catch (ErrorVacaciones e) { c.Response.StatusCode=e.Estado; await c.Response.WriteAsJsonAsync(new { detalle=e.Message }); }
    catch (AntiforgeryValidationException) { c.Response.StatusCode=400; await c.Response.WriteAsJsonAsync(new { detalle="La sesión necesita actualizarse." }); }
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.Use(async (c, siguiente) =>
{
    if (c.Request.Path.StartsWithSegments("/api") && c.Request.Path != "/api/whatsapp/webhook" &&
        !HttpMethods.IsGet(c.Request.Method) && !HttpMethods.IsHead(c.Request.Method))
        await c.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(c);
    await siguiente();
});

var api = app.MapGroup("/api");
api.MapGet("/salud", () => Results.Ok(new { estado="disponible", demostracion=accesoRapido, ejemplos=demostracion }));
api.MapGet("/sesion/csrf", (HttpContext c, IAntiforgery a) =>
{
    var token=a.GetAndStoreTokens(c);
    c.Response.Cookies.Append("XSRF-TOKEN", token.RequestToken!, new CookieOptions
    {
        HttpOnly=false, Secure=!app.Environment.IsDevelopment() || c.Request.IsHttps, SameSite=SameSiteMode.Lax, Path="/"
    });
    return Results.NoContent();
});
api.MapPost("/sesion/ingresar", async (Ingreso datos, Gestion g, HttpContext c, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(datos.Correo) || string.IsNullOrWhiteSpace(datos.Clave)) return Results.Unauthorized();
    var usuario=await g.IngresarAsync(datos.Correo,datos.Clave,ct);
    if (usuario is null) return Results.Unauthorized();
    var identidad=new ClaimsIdentity([new(ClaimTypes.NameIdentifier,usuario.Id),new(ClaimTypes.Name,usuario.Correo),
        new(ClaimTypes.Role,usuario.Rol.ToString()),new("version",usuario.Version.ToString())],CookieAuthenticationDefaults.AuthenticationScheme);
    await c.SignInAsync(new ClaimsPrincipal(identidad));
    return Results.Ok(usuario);
}).RequireRateLimiting("ingreso");
var privado=api.MapGroup("").RequireAuthorization();
privado.MapPost("/sesion/salir", async (HttpContext c) => { await c.SignOutAsync(); return Results.NoContent(); });
privado.MapPost("/sesion/clave", (CambioClave d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.CambiarClaveAsync(Actor(p),d.Actual,d.Nueva,ct));
privado.MapGet("/panel", (int anio,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.PanelAsync(Actor(p),anio,ct));
privado.MapPost("/solicitudes/previsualizar", (DatosSolicitud d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.PrevisualizarAsync(Actor(p),d,ct));
privado.MapPost("/solicitudes", (DatosSolicitud d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.SolicitarAsync(Actor(p),d,ct));
privado.MapPost("/solicitudes/{id}/decision", (string id,DatosDecision d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.DecidirAsync(Actor(p),id,d,ct));
privado.MapGet("/solicitudes/{id}/calendario.ics", async (string id,Gestion g,ClaimsPrincipal p,CancellationToken ct) =>
    Results.File(System.Text.Encoding.UTF8.GetBytes(await g.CalendarioIcsAsync(Actor(p),id,ct)),"text/calendar; charset=utf-8","vacaciones.ics"));
var rrhh=privado.MapGroup("/rrhh").RequireAuthorization(p => p.RequireRole("RRHH"));
rrhh.MapPost("/sucursales", (DatosSucursal d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.GuardarSucursalAsync(Actor(p),null,d,ct));
rrhh.MapPut("/sucursales/{id}", (string id,DatosSucursal d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.GuardarSucursalAsync(Actor(p),id,d,ct));
rrhh.MapPost("/empleados", (DatosEmpleado d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.GuardarEmpleadoAsync(Actor(p),null,d,ct));
rrhh.MapPut("/empleados/{id}", (string id,DatosEmpleado d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.GuardarEmpleadoAsync(Actor(p),id,d,ct));
rrhh.MapPut("/empleados/{id}/saldo", (string id,DiasAsignados d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.AsignarAsync(Actor(p),id,d.Anio,d.Dias,ct));
rrhh.MapPost("/reglas", (Pareja d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.CrearReglaAsync(Actor(p),d.EmpleadoA,d.EmpleadoB,ct));
rrhh.MapDelete("/reglas/{id}", (string id,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.BorrarReglaAsync(Actor(p),id,ct));
rrhh.MapPost("/festivos", (DatosFestivo d,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.AgregarFestivoAsync(Actor(p),d,ct));
rrhh.MapDelete("/festivos/{id}", (string id,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.BorrarFestivoAsync(Actor(p),id,ct));
rrhh.MapPost("/calendarios/{anio}/validar", (int anio,Gestion g,ClaimsPrincipal p,CancellationToken ct) => g.ValidarCalendarioAsync(Actor(p),anio,ct));
api.MapGet("/whatsapp/webhook", (HttpContext c, ChatbotWhatsApp bot) => bot.Verificar(c.Request.Query));
api.MapPost("/whatsapp/webhook", (HttpRequest r, ChatbotWhatsApp bot, CancellationToken ct) => bot.RecibirAsync(r,ct));
app.Run();

static string Actor(ClaimsPrincipal p) => p.FindFirstValue(ClaimTypes.NameIdentifier)!;
record Ingreso(string Correo,string Clave);
record CambioClave(string Actual,string Nueva);
record DiasAsignados(int Anio,int Dias);
record Pareja(string EmpleadoA,string EmpleadoB);
