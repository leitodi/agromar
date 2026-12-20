using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Agromar.Dominio;

namespace Agromar.Aplicacion;

public sealed class Gestion(IRepositorioEmpresa repositorio, ICuentasSeguras seguridad, TimeProvider reloj)
{
    private DateTime Ahora => reloj.GetUtcNow().UtcDateTime;
    public DateOnly Hoy => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(Ahora, TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid")));

    public async Task<Identidad?> IngresarAsync(string correo, string clave, CancellationToken ct)
    {
        var cuenta = (await repositorio.LeerAsync(ct)).Cuentas.FirstOrDefault(x => x.Activa && x.Correo == correo.Trim().ToLowerInvariant());
        return cuenta is not null && seguridad.Verificar(cuenta.Hash, clave) ? IdentidadDe(cuenta) : null;
    }

    public async Task<Identidad?> IdentificarAsync(string id, CancellationToken ct) =>
        (await repositorio.LeerAsync(ct)).Cuentas.FirstOrDefault(x => x.Id == id && x.Activa) is { } cuenta ? IdentidadDe(cuenta) : null;

    public async Task<VistaPanel> PanelAsync(string actor, int anio, CancellationToken ct)
    {
        if (anio is < 2000 or > 2100) throw new ErrorVacaciones("Año inválido.");
        var empresa = await repositorio.LeerAsync(ct);
        var cuenta = CuentaActiva(empresa, actor);
        var admin = cuenta.Rol == Rol.RRHH;
        var empleado = empresa.Empleados.FirstOrDefault(x => x.Id == cuenta.IdEmpleado);
        var sucursales = empresa.Sucursales.Where(x => admin || x.Id == empleado?.IdSucursal).ToArray();
        var empleados = empresa.Empleados.Where(x => admin || x.Id == cuenta.IdEmpleado)
            .Select(x => new VistaEmpleado(x.Id, x.Nombre, x.Apellido, seguridad.Descifrar(x.DocumentoProtegido),
                x.Correo, x.IdSucursal, x.Departamento, x.Activo, ReglasVacaciones.CalcularSaldo(empresa, x.Id, anio, Hoy))).ToArray();
        // Completar las semanas que cruzan el cambio de año sin ampliar el historial anual.
        var desde = new DateOnly(anio, 1, 1).AddDays(-6);
        var hasta = new DateOnly(anio, 12, 31).AddDays(6);
        var visibles = empresa.Solicitudes.Where(x => x.Desde <= hasta && x.Hasta >= desde)
            .Where(x => admin || x.IdEmpleado == cuenta.IdEmpleado || x.IdSucursal == empleado?.IdSucursal && x.Estado == EstadoSolicitud.Aprobada)
            .OrderByDescending(x => x.Desde).ToArray();
        var solicitudes = visibles.Where(x => x.Desde.Year <= anio && x.Hasta.Year >= anio)
            .Select(x => Visible(empresa, x, admin || x.IdEmpleado == cuenta.IdEmpleado)).ToArray();
        var festivos = empresa.Festivos.Where(x => x.Fecha >= desde && x.Fecha <= hasta &&
            (admin || x.Municipio is null || x.Municipio == sucursales.FirstOrDefault()?.Municipio)).ToArray();
        var personas = empresa.Empleados.ToDictionary(x => x.Id);
        var sedes = empresa.Sucursales.ToDictionary(x => x.Id);
        var vacaciones = visibles.Where(x => x.Estado == EstadoSolicitud.Aprobada).Select(x =>
        {
            var persona = personas[x.IdEmpleado];
            return new VacacionAlmanaque(x.Id, persona.Id, persona.NombreCompleto, persona.Departamento,
                x.IdSucursal, sedes[x.IdSucursal].Nombre, x.Desde, x.Hasta, x.DiasHabiles.Length);
        }).ToArray();
        return new(IdentidadDe(cuenta), anio, Hoy, empleados, sucursales, solicitudes, admin ? empresa.Incompatibilidades.ToArray() : [],
            festivos.Where(x => x.Fecha.Year == anio).ToArray(), empresa.CalendariosValidados.ToArray(),
            admin ? empresa.Auditoria.OrderByDescending(x => x.FechaUtc).ToArray() : [], new(vacaciones, festivos));
    }

    public async Task<VistaPrevia> PrevisualizarAsync(string actor, DatosSolicitud datos, CancellationToken ct)
    {
        var empresa = await repositorio.LeerAsync(ct);
        var empleado = EmpleadoPropio(empresa, CuentaActiva(empresa, actor));
        return Previsualizar(empresa, empleado, datos);
    }

    public Task<string> SolicitarAsync(string actor, DatosSolicitud datos, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            var empleado = EmpleadoPropio(empresa, cuenta);
            var previa = Previsualizar(empresa, empleado, datos);
            var solicitud = new Solicitud(Id(), empleado.Id, empleado.IdSucursal, datos.Desde, datos.Hasta, previa.DiasHabiles,
                EstadoSolicitud.Pendiente, Opcional(datos.Nota, 300), Ahora, cuenta.Id);
            empresa.Solicitudes.Add(solicitud);
            Auditar(empresa, cuenta, "Solicitud registrada", solicitud.Id,
                $"{solicitud.Desde:dd/MM/yyyy} a {solicitud.Hasta:dd/MM/yyyy}, {solicitud.DiasHabiles.Length} días reservados.");
            return solicitud.Id;
        }, ct);

    public Task<bool> DecidirAsync(string actor, string id, DatosDecision decision, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            var indice = empresa.Solicitudes.FindIndex(x => x.Id == id);
            if (indice < 0) throw new ErrorVacaciones("Solicitud inexistente.", 404);
            var solicitud = empresa.Solicitudes[indice];
            if (decision.Estado == EstadoSolicitud.Anulada)
            {
                if (cuenta.Rol != Rol.RRHH && cuenta.IdEmpleado != solicitud.IdEmpleado) throw new ErrorVacaciones("Acceso denegado.", 403);
                if (solicitud.Estado != EstadoSolicitud.Pendiente && !(cuenta.Rol == Rol.RRHH && solicitud.Estado == EstadoSolicitud.Aprobada && solicitud.Desde >= Hoy))
                    throw new ErrorVacaciones("La solicitud no se puede anular en su estado actual.", 409);
            }
            else
            {
                ExigirAdmin(cuenta);
                if (solicitud.Estado != EstadoSolicitud.Pendiente || decision.Estado is not (EstadoSolicitud.Aprobada or EstadoSolicitud.Rechazada))
                    throw new ErrorVacaciones("La solicitud ya fue resuelta.", 409);
                if (decision.Estado == EstadoSolicitud.Aprobada)
                    ReglasVacaciones.Comprobar(empresa, BuscarEmpleado(empresa, solicitud.IdEmpleado), solicitud.IdSucursal,
                        solicitud.Desde, solicitud.Hasta, solicitud.DiasHabiles, Hoy, id);
            }
            var motivo = decision.Estado == EstadoSolicitud.Rechazada ? Texto(decision.Motivo, 300, "Motivo del rechazo") : Opcional(decision.Motivo, 300);
            empresa.Solicitudes[indice] = solicitud with { Estado = decision.Estado, DecididaPor = cuenta.Id, DecididaUtc = Ahora, Motivo = motivo };
            Auditar(empresa, cuenta, $"Solicitud {decision.Estado.ToString().ToLowerInvariant()}", id, motivo ?? solicitud.Estado.ToString());
            return true;
        }, ct);

    public Task<string> GuardarSucursalAsync(string actor, string? id, DatosSucursal datos, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            if (datos.MaximoAusentes < 1) throw new ErrorVacaciones("El máximo simultáneo debe ser mayor que cero.");
            var nombre = Texto(datos.Nombre, 100, "Sucursal");
            var municipio = Texto(datos.Municipio, 100, "Municipio");
            var anterior = empresa.Sucursales.FirstOrDefault(x => x.Id == id);
            if (id is not null && anterior is null) throw new ErrorVacaciones("Sucursal inexistente.", 404);
            if (empresa.Sucursales.Any(x => x.Id != id && x.Nombre.Equals(nombre, StringComparison.OrdinalIgnoreCase)))
                throw new ErrorVacaciones("Ya existe una sucursal con ese nombre.", 409);
            if (anterior is not null)
            {
                var vigentes = empresa.Solicitudes.Where(x => x.IdSucursal == id && x.Ocupa && x.Hasta >= Hoy).ToArray();
                if (anterior.Municipio != municipio && vigentes.Length > 0)
                    throw new ErrorVacaciones("Revisá las vacaciones futuras antes de cambiar el municipio.", 409);
                if (vigentes.SelectMany(x => x.DiasHabiles.Where(d => d >= Hoy)).GroupBy(d => d).Any(g => g.Count() > datos.MaximoAusentes))
                    throw new ErrorVacaciones("El nuevo máximo entra en conflicto con vacaciones reservadas.", 409);
                empresa.Sucursales.Remove(anterior);
            }
            var nueva = new Sucursal(id ?? Id(), nombre, municipio, datos.MaximoAusentes);
            empresa.Sucursales.Add(nueva);
            Auditar(empresa, cuenta, anterior is null ? "Sucursal creada" : "Sucursal modificada", nueva.Id,
                $"{nombre} · {municipio} · máximo {datos.MaximoAusentes}. Anterior: {anterior?.MaximoAusentes}");
            return nueva.Id;
        }, ct);

    public Task<string> GuardarEmpleadoAsync(string actor, string? id, DatosEmpleado datos, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            var nombre = Texto(datos.Nombre, 80, "Nombre");
            var apellido = Texto(datos.Apellido, 100, "Apellido");
            var documento = Texto(datos.Documento, 40, "Documento").ToUpperInvariant();
            var correo = Texto(datos.Correo, 254, "Correo").ToLowerInvariant();
            if (!new EmailAddressAttribute().IsValid(correo)) throw new ErrorVacaciones("Correo inválido.");
            if (!empresa.Sucursales.Any(x => x.Id == datos.IdSucursal)) throw new ErrorVacaciones("Elegí una sucursal.");
            var anterior = empresa.Empleados.FirstOrDefault(x => x.Id == id);
            if (id is not null && anterior is null) throw new ErrorVacaciones("Empleado inexistente.", 404);
            if (empresa.Cuentas.Any(x => x.IdEmpleado != id && x.Correo == correo) || empresa.Cuentas.Any(x => x.IdEmpleado is null && x.Correo == correo))
                throw new ErrorVacaciones("Ese correo ya está en uso.", 409);
            if (empresa.Empleados.Any(x => x.Id != id && seguridad.Descifrar(x.DocumentoProtegido) == documento))
                throw new ErrorVacaciones("Ese documento ya está registrado.", 409);
            if (anterior is not null && (anterior.IdSucursal != datos.IdSucursal || !datos.Activo) &&
                empresa.Solicitudes.Any(x => x.IdEmpleado == id && x.Ocupa && x.Hasta >= Hoy))
                throw new ErrorVacaciones("Resolvé las vacaciones futuras del empleado antes de modificar su sucursal o estado.", 409);
            var empleado = new Empleado(id ?? Id(), nombre, apellido, seguridad.Proteger(documento), correo, datos.IdSucursal,
                Opcional(datos.Departamento, 100) ?? "", datos.Activo);
            var acceso = empresa.Cuentas.SingleOrDefault(x => x.IdEmpleado == empleado.Id);
            var actualizarClave = !string.IsNullOrWhiteSpace(datos.Clave);
            if (acceso is null || actualizarClave)
            {
                if (datos.Clave is not { Length: >= 12 and <= 200 }) throw new ErrorVacaciones("La contraseña debe tener entre 12 y 200 caracteres.");
            }
            if (anterior is not null) empresa.Empleados.Remove(anterior);
            empresa.Empleados.Add(empleado);
            if (acceso is not null)
            {
                empresa.Cuentas.Remove(acceso);
                var version = acceso.Version + (actualizarClave || acceso.Activa != datos.Activo || acceso.Correo != correo ? 1 : 0);
                empresa.Cuentas.Add(acceso with { Correo = correo, Activa = datos.Activo, Version = version,
                    Hash = actualizarClave ? seguridad.Hash(datos.Clave!) : acceso.Hash });
            }
            else empresa.Cuentas.Add(new(Id(), empleado.Id, correo, seguridad.Hash(datos.Clave!), Rol.Empleado, datos.Activo));
            if (anterior is not null && anterior.IdSucursal != empleado.IdSucursal)
                empresa.Incompatibilidades.RemoveAll(x => x.EmpleadoA == empleado.Id || x.EmpleadoB == empleado.Id);
            Auditar(empresa, cuenta, anterior is null ? "Empleado creado" : "Empleado modificado", empleado.Id,
                $"{empleado.NombreCompleto} · {datos.IdSucursal} · {(datos.Activo ? "activo" : "inactivo")}");
            return empleado.Id;
        }, ct);

    public Task<bool> AsignarAsync(string actor, string empleado, int anio, int dias, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            BuscarEmpleado(empresa, empleado);
            if (anio is < 2000 or > 2100 || dias is < 0 or > 366) throw new ErrorVacaciones("Año o cantidad de días inválidos.");
            var saldo = ReglasVacaciones.CalcularSaldo(empresa, empleado, anio, Hoy);
            if (dias < saldo.Asignados - saldo.Disponibles)
                throw new ErrorVacaciones("El nuevo saldo es menor que los días disfrutados y reservados.", 409);
            empresa.Asignaciones.RemoveAll(x => x.IdEmpleado == empleado && x.Anio == anio);
            empresa.Asignaciones.Add(new(empleado, anio, dias));
            Auditar(empresa, cuenta, "Saldo anual asignado", empleado, $"{anio}: de {saldo.Asignados} a {dias} días.");
            return true;
        }, ct);

    public Task<string> CrearReglaAsync(string actor, string primero, string segundo, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            var a = BuscarEmpleado(empresa, primero);
            var b = BuscarEmpleado(empresa, segundo);
            if (a.Id == b.Id || a.IdSucursal != b.IdSucursal) throw new ErrorVacaciones("Elegí dos empleados distintos de la misma sucursal.");
            if (!a.Activo || !b.Activo) throw new ErrorVacaciones("Los empleados deben estar activos.");
            if (empresa.Incompatibilidades.Any(x => (x.EmpleadoA == primero && x.EmpleadoB == segundo) || (x.EmpleadoA == segundo && x.EmpleadoB == primero)))
                throw new ErrorVacaciones("La incompatibilidad ya existe.", 409);
            var diasA = empresa.Solicitudes.Where(x => x.IdEmpleado == primero && x.Ocupa).SelectMany(x => x.DiasHabiles).Where(x => x >= Hoy).ToHashSet();
            if (empresa.Solicitudes.Where(x => x.IdEmpleado == segundo && x.Ocupa).SelectMany(x => x.DiasHabiles).Any(diasA.Contains))
                throw new ErrorVacaciones("Ya tienen vacaciones coincidentes. Resolvé esas solicitudes primero.", 409);
            var regla = new Incompatibilidad(Id(), primero, segundo);
            empresa.Incompatibilidades.Add(regla);
            Auditar(empresa, cuenta, "Incompatibilidad creada", regla.Id, $"{a.NombreCompleto} / {b.NombreCompleto}");
            return regla.Id;
        }, ct);

    public Task<bool> BorrarReglaAsync(string actor, string id, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            var regla = empresa.Incompatibilidades.FirstOrDefault(x => x.Id == id) ?? throw new ErrorVacaciones("Regla inexistente.", 404);
            empresa.Incompatibilidades.Remove(regla);
            Auditar(empresa, cuenta, "Incompatibilidad eliminada", id, $"{regla.EmpleadoA} / {regla.EmpleadoB}");
            return true;
        }, ct);

    public Task<string> AgregarFestivoAsync(string actor, DatosFestivo datos, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            var municipio = Opcional(datos.Municipio, 100);
            if (empresa.Festivos.Any(x => x.Fecha == datos.Fecha && x.Municipio == municipio))
                throw new ErrorVacaciones("El festivo ya existe.", 409);
            if (empresa.Solicitudes.Any(x => x.Ocupa && x.DiasHabiles.Contains(datos.Fecha) &&
                (municipio is null || empresa.Sucursales.Any(s => s.Id == x.IdSucursal && s.Municipio == municipio))))
                throw new ErrorVacaciones("Hay solicitudes que contabilizan ese día. Revisalas antes de cambiar el calendario.", 409);
            var festivo = new Festivo(Id(), datos.Fecha, Texto(datos.Nombre, 120, "Festivo"), municipio);
            empresa.Festivos.Add(festivo);
            Auditar(empresa, cuenta, "Festivo creado", festivo.Id, $"{datos.Fecha:dd/MM/yyyy} · {festivo.Nombre}");
            return festivo.Id;
        }, ct);

    public Task<bool> BorrarFestivoAsync(string actor, string id, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            var festivo = empresa.Festivos.FirstOrDefault(x => x.Id == id) ?? throw new ErrorVacaciones("Festivo inexistente.", 404);
            if (empresa.Solicitudes.Any(x => x.Ocupa && x.Desde <= festivo.Fecha && x.Hasta >= festivo.Fecha &&
                (festivo.Municipio is null || empresa.Sucursales.Any(s => s.Id == x.IdSucursal && s.Municipio == festivo.Municipio))))
                throw new ErrorVacaciones("Hay solicitudes afectadas por este festivo. Revisalas primero.", 409);
            empresa.Festivos.Remove(festivo);
            Auditar(empresa, cuenta, "Festivo eliminado", id, $"{festivo.Fecha:dd/MM/yyyy} · {festivo.Nombre}");
            return true;
        }, ct);

    public Task<bool> ValidarCalendarioAsync(string actor, int anio, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            ExigirAdmin(cuenta);
            if (anio is < 2000 or > 2100) throw new ErrorVacaciones("Año inválido.");
            if (!empresa.CalendariosValidados.Contains(anio)) empresa.CalendariosValidados.Add(anio);
            Auditar(empresa, cuenta, "Calendario de festivos validado", anio.ToString(), "Confirmado por RRHH.");
            return true;
        }, ct);

    public Task<bool> CambiarClaveAsync(string actor, string actual, string nueva, CancellationToken ct) =>
        CambiarAsync(actor, (empresa, cuenta) =>
        {
            if (!seguridad.Verificar(cuenta.Hash, actual) || nueva is not { Length: >= 12 and <= 200 })
                throw new ErrorVacaciones("Revisá la contraseña actual y elegí una nueva de al menos 12 caracteres.");
            empresa.Cuentas[empresa.Cuentas.IndexOf(cuenta)] = cuenta with { Hash = seguridad.Hash(nueva), Version = cuenta.Version + 1 };
            Auditar(empresa, cuenta, "Contraseña actualizada", cuenta.Id, "");
            return true;
        }, ct);

    public async Task<string> CalendarioIcsAsync(string actor, string id, CancellationToken ct)
    {
        var empresa = await repositorio.LeerAsync(ct);
        var cuenta = CuentaActiva(empresa, actor);
        var solicitud = empresa.Solicitudes.FirstOrDefault(x => x.Id == id && x.Estado == EstadoSolicitud.Aprobada)
            ?? throw new ErrorVacaciones("Vacaciones aprobadas no encontradas.", 404);
        if (cuenta.Rol != Rol.RRHH && cuenta.IdEmpleado != solicitud.IdEmpleado) throw new ErrorVacaciones("Acceso denegado.", 403);
        return string.Join("\r\n", new[] { "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//Agromar//Vacaciones//ES", "CALSCALE:GREGORIAN",
            "BEGIN:VEVENT", $"UID:{solicitud.Id}@agromar-vacaciones", $"DTSTAMP:{Ahora:yyyyMMdd'T'HHmmss'Z'}",
            $"DTSTART;VALUE=DATE:{solicitud.Desde:yyyyMMdd}", $"DTEND;VALUE=DATE:{solicitud.Hasta.AddDays(1):yyyyMMdd}",
            "SUMMARY:Vacaciones - Agromar", "TRANSP:OPAQUE", "STATUS:CONFIRMED", "END:VEVENT", "END:VCALENDAR", "" });
    }

    private VistaPrevia Previsualizar(Empresa empresa, Empleado empleado, DatosSolicitud datos)
    {
        if (datos.Desde < Hoy) throw new ErrorVacaciones("Elegí una fecha de inicio a partir de hoy.");
        var sede = empresa.Sucursales.Single(x => x.Id == empleado.IdSucursal);
        var dias = ReglasVacaciones.DiasHabiles(empresa, sede, datos.Desde, datos.Hasta);
        ReglasVacaciones.Comprobar(empresa, empleado, sede.Id, datos.Desde, datos.Hasta, dias, Hoy);
        return new(dias, dias.GroupBy(d => d.Year).ToDictionary(g => g.Key,
            g => ReglasVacaciones.CalcularSaldo(empresa, empleado.Id, g.Key, Hoy).Disponibles - g.Count()));
    }

    private async Task<T> CambiarAsync<T>(string actor, Func<Empresa, Cuenta, T> operacion, CancellationToken ct)
    {
        for (var intento = 0; intento < 12; intento++)
        {
            var empresa = await repositorio.LeerAsync(ct);
            var revision = empresa.Revision;
            var resultado = operacion(empresa, CuentaActiva(empresa, actor));
            if (await repositorio.GuardarAsync(empresa, revision, ct)) return resultado;
        }
        throw new ErrorVacaciones("Otra operación modificó los datos. Volvé a intentarlo.", 409);
    }

    private void Auditar(Empresa empresa, Cuenta cuenta, string accion, string registro, string detalle) =>
        empresa.Auditoria.Add(new(Id(), Ahora, cuenta.Correo, accion, registro, detalle));
    private static Identidad IdentidadDe(Cuenta cuenta) => new(cuenta.Id, cuenta.IdEmpleado, cuenta.Correo, cuenta.Rol, cuenta.Version);
    private static Cuenta CuentaActiva(Empresa empresa, string id) =>
        empresa.Cuentas.SingleOrDefault(x => x.Id == id && x.Activa) ?? throw new ErrorVacaciones("Sesión inválida.", 401);
    private static Empleado BuscarEmpleado(Empresa empresa, string id) =>
        empresa.Empleados.SingleOrDefault(x => x.Id == id) ?? throw new ErrorVacaciones("Empleado inexistente.", 404);
    private static Empleado EmpleadoPropio(Empresa empresa, Cuenta cuenta) =>
        cuenta.IdEmpleado is { } id ? BuscarEmpleado(empresa, id) : throw new ErrorVacaciones("Esta cuenta es de administración.", 403);
    private static void ExigirAdmin(Cuenta cuenta)
    {
        if (cuenta.Rol != Rol.RRHH) throw new ErrorVacaciones("Acceso reservado a RRHH.", 403);
    }
    private static VistaSolicitud Visible(Empresa empresa, Solicitud s, bool privada) =>
        new(s.Id, s.IdEmpleado, BuscarEmpleado(empresa, s.IdEmpleado).NombreCompleto, s.IdSucursal, s.Desde, s.Hasta,
            s.DiasHabiles, s.Estado, privada ? s.Nota : null, s.CreadaUtc,
            privada ? empresa.Cuentas.FirstOrDefault(x => x.Id == s.CreadaPor)?.Correo ?? "" : "",
            privada ? empresa.Cuentas.FirstOrDefault(x => x.Id == s.DecididaPor)?.Correo : null,
            privada ? s.DecididaUtc : null, privada ? s.Motivo : null);
    private static string Id() => Guid.NewGuid().ToString("N");
    private static string Texto(string? valor, int maximo, string etiqueta) =>
        !string.IsNullOrWhiteSpace(valor) && valor.Trim().Length <= maximo ? valor.Trim() : throw new ErrorVacaciones($"{etiqueta} es obligatorio y admite hasta {maximo} caracteres.");
    private static string? Opcional(string? valor, int maximo) =>
        string.IsNullOrWhiteSpace(valor) ? null : Texto(valor, maximo, "Texto");
}
