namespace Agromar.Dominio;

public static class ReglasVacaciones
{
    public static Saldo CalcularSaldo(Empresa empresa, string empleado, int anio, DateOnly hoy)
    {
        var dias = empresa.Solicitudes.Where(x => x.IdEmpleado == empleado && x.Ocupa)
            .SelectMany(x => x.DiasHabiles.Where(d => d.Year == anio).Select(d => (x.Estado, Fecha: d))).ToArray();
        return new(anio, empresa.Asignaciones.SingleOrDefault(x => x.IdEmpleado == empleado && x.Anio == anio)?.Dias ?? 0,
            dias.Count(x => x.Estado == EstadoSolicitud.Aprobada && x.Fecha < hoy),
            dias.Count(x => x.Estado == EstadoSolicitud.Aprobada && x.Fecha >= hoy),
            dias.Count(x => x.Estado == EstadoSolicitud.Pendiente));
    }

    public static DateOnly[] DiasHabiles(Empresa empresa, Sucursal sucursal, DateOnly desde, DateOnly hasta)
    {
        if (hasta < desde || hasta.DayNumber - desde.DayNumber > 365)
            throw new ErrorVacaciones("Elegí un intervalo válido de hasta un año.");
        var resultados = new List<DateOnly>();
        var festivos = empresa.Festivos.Where(x => x.Municipio is null || x.Municipio == sucursal.Municipio).Select(x => x.Fecha).ToHashSet();
        for (var dia = desde; ; dia = dia.AddDays(1))
        {
            if (!empresa.CalendariosValidados.Contains(dia.Year))
                throw new ErrorVacaciones($"RRHH todavía debe validar los festivos de {dia.Year}.");
            if (dia.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !festivos.Contains(dia)) resultados.Add(dia);
            if (dia == hasta) break;
        }
        if (resultados.Count == 0) throw new ErrorVacaciones("El intervalo no contiene días hábiles.");
        return resultados.ToArray();
    }

    public static void Comprobar(Empresa empresa, Empleado empleado, string sucursalId, DateOnly desde, DateOnly hasta,
        DateOnly[] dias, DateOnly hoy, string? excluir = null)
    {
        if (!empleado.Activo) throw new ErrorVacaciones("El empleado está inactivo.");
        var sede = empresa.Sucursales.Single(x => x.Id == sucursalId);
        var ocupadas = empresa.Solicitudes.Where(x => x.Ocupa && x.Id != excluir).ToArray();
        if (ocupadas.Any(x => x.IdEmpleado == empleado.Id && x.Desde <= hasta && x.Hasta >= desde))
            throw new ErrorVacaciones("Ya tenés una solicitud que coincide con esas fechas.", 409);
        foreach (var grupo in dias.GroupBy(x => x.Year))
        {
            var saldo = CalcularSaldo(empresa, empleado.Id, grupo.Key, hoy).Disponibles;
            var anterior = empresa.Solicitudes.FirstOrDefault(x => x.Id == excluir && x.Ocupa);
            if (anterior is not null) saldo += anterior.DiasHabiles.Count(x => x.Year == grupo.Key);
            if (saldo < grupo.Count()) throw new ErrorVacaciones($"Saldo insuficiente en {grupo.Key}: quedan {saldo} días y solicitás {grupo.Count()}.", 409);
        }
        var incompatibles = empresa.Incompatibilidades.Where(x => x.EmpleadoA == empleado.Id || x.EmpleadoB == empleado.Id)
            .Select(x => x.EmpleadoA == empleado.Id ? x.EmpleadoB : x.EmpleadoA).ToHashSet();
        foreach (var dia in dias)
        {
            var ausentes = ocupadas.Where(x => x.IdSucursal == sucursalId && x.DiasHabiles.Contains(dia)).ToArray();
            var conflicto = ausentes.FirstOrDefault(x => incompatibles.Contains(x.IdEmpleado));
            if (conflicto is not null)
            {
                var nombre = empresa.Empleados.Single(x => x.Id == conflicto.IdEmpleado).NombreCompleto;
                throw new ErrorVacaciones($"El {dia:dd/MM/yyyy} coincide con {nombre}, con quien existe una incompatibilidad.", 409);
            }
            if (ausentes.Select(x => x.IdEmpleado).Distinct().Count() >= sede.MaximoAusentes)
                throw new ErrorVacaciones($"El {dia:dd/MM/yyyy} se alcanzó el máximo de {sede.MaximoAusentes} ausentes de {sede.Nombre}.", 409);
        }
    }
}
