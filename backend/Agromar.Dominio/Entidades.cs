namespace Agromar.Dominio;

public enum Rol { Empleado, RRHH }
public enum EstadoSolicitud { Pendiente, Aprobada, Rechazada, Anulada }

public sealed record Sucursal(string Id, string Nombre, string Municipio, int MaximoAusentes);
public sealed record Empleado(string Id, string Nombre, string Apellido, string DocumentoProtegido, string Correo,
    string IdSucursal, string Departamento, bool Activo = true)
{
    public string NombreCompleto => $"{Nombre} {Apellido}";
}
public sealed record Cuenta(string Id, string? IdEmpleado, string Correo, string Hash, Rol Rol, bool Activa = true, int Version = 0);
public sealed record Asignacion(string IdEmpleado, int Anio, int Dias);
public sealed record Incompatibilidad(string Id, string EmpleadoA, string EmpleadoB);
public sealed record Festivo(string Id, DateOnly Fecha, string Nombre, string? Municipio);
public sealed record Solicitud(string Id, string IdEmpleado, string IdSucursal, DateOnly Desde, DateOnly Hasta,
    DateOnly[] DiasHabiles, EstadoSolicitud Estado, string? Nota, DateTime CreadaUtc, string CreadaPor,
    string? DecididaPor = null, DateTime? DecididaUtc = null, string? Motivo = null)
{
    public bool Ocupa => Estado is EstadoSolicitud.Pendiente or EstadoSolicitud.Aprobada;
}
public sealed record EntradaAuditoria(string Id, DateTime FechaUtc, string Actor, string Accion, string Registro, string Detalle);
public sealed record Saldo(int Anio, int Asignados, int Disfrutados, int AprobadosFuturos, int Pendientes)
{
    public int Disponibles => Asignados - Disfrutados - AprobadosFuturos - Pendientes;
}

public sealed class Empresa
{
    public string Id { get; set; } = "AGROMAR";
    public long Revision { get; set; }
    public List<Sucursal> Sucursales { get; set; } = [];
    public List<Empleado> Empleados { get; set; } = [];
    public List<Cuenta> Cuentas { get; set; } = [];
    public List<Asignacion> Asignaciones { get; set; } = [];
    public List<Solicitud> Solicitudes { get; set; } = [];
    public List<Incompatibilidad> Incompatibilidades { get; set; } = [];
    public List<Festivo> Festivos { get; set; } = [];
    public List<int> CalendariosValidados { get; set; } = [];
    public List<EntradaAuditoria> Auditoria { get; set; } = [];
}

public sealed class ErrorVacaciones(string mensaje, int estado = 400) : Exception(mensaje)
{
    public int Estado { get; } = estado;
}
