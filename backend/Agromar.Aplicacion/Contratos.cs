using Agromar.Dominio;

namespace Agromar.Aplicacion;

public interface IRepositorioEmpresa
{
    Task<Empresa> LeerAsync(CancellationToken ct);
    Task<bool> GuardarAsync(Empresa empresa, long revision, CancellationToken ct);
}

public interface ICuentasSeguras
{
    string Hash(string clave);
    bool Verificar(string hash, string clave);
    string Proteger(string texto);
    string Descifrar(string texto);
}

public sealed record Identidad(string Id, string? IdEmpleado, string Correo, Rol Rol, int Version);
public sealed record DatosSucursal(string Nombre, string Municipio, int MaximoAusentes);
public sealed record DatosEmpleado(string Nombre, string Apellido, string Documento, string Correo, string IdSucursal,
    string Departamento, bool Activo, string? Clave);
public sealed record DatosSolicitud(DateOnly Desde, DateOnly Hasta, string? Nota);
public sealed record DatosDecision(EstadoSolicitud Estado, string? Motivo);
public sealed record DatosFestivo(DateOnly Fecha, string Nombre, string? Municipio);
public sealed record VistaEmpleado(string Id, string Nombre, string Apellido, string? Documento, string? Correo,
    string IdSucursal, string Departamento, bool Activo, Saldo Saldo);
public sealed record VistaSolicitud(string Id, string IdEmpleado, string NombreEmpleado, string IdSucursal, DateOnly Desde,
    DateOnly Hasta, DateOnly[] DiasHabiles, EstadoSolicitud Estado, string? Nota, DateTime CreadaUtc, string CreadaPor,
    string? DecididaPor, DateTime? DecididaUtc, string? Motivo);
public sealed record VacacionAlmanaque(string Id, string IdEmpleado, string NombreEmpleado, string Departamento,
    string IdSucursal, string Sucursal, DateOnly Desde, DateOnly Hasta, int DiasHabiles);
public sealed record VistaAlmanaque(VacacionAlmanaque[] Vacaciones, Festivo[] Festivos);
public sealed record VistaPanel(Identidad Identidad, int Anio, DateOnly Hoy, VistaEmpleado[] Empleados, Sucursal[] Sucursales,
    VistaSolicitud[] Solicitudes, Incompatibilidad[] Reglas, Festivo[] Festivos, int[] Calendarios, EntradaAuditoria[] Auditoria,
    VistaAlmanaque Almanaque);
public sealed record VistaPrevia(DateOnly[] DiasHabiles, Dictionary<int, int> DisponiblesDespues);
