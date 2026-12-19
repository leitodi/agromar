using Agromar.Dominio;

namespace Agromar.Aplicacion;

public static class DatosIniciales
{
    public static Empresa Crear(bool demo, string? correo, string? clave, string? claveEmpleados, ICuentasSeguras seguridad, TimeProvider reloj)
    {
        if (string.IsNullOrWhiteSpace(correo) || string.IsNullOrWhiteSpace(clave) || clave.Length < 12)
            throw new InvalidOperationException("Configura el correo y la contraseña inicial de RRHH.");
        if (demo && (string.IsNullOrWhiteSpace(claveEmpleados) || claveEmpleados.Length < 12))
            throw new InvalidOperationException("Configura la contraseña de los empleados ficticios.");
        var empresa = new Empresa();
        empresa.Cuentas.Add(new("rrhh", null, correo.Trim().ToLowerInvariant(), seguridad.Hash(clave), Rol.RRHH));
        // Calendario de Baleares 2027 publicado por el Govern.
        (int Mes, int Dia, string Nombre)[] comunes =
        [
            (1,1,"Año Nuevo"), (1,6,"Epifanía"), (3,1,"Día de las Illes Balears"),
            (3,25,"Jueves Santo"), (3,26,"Viernes Santo"), (3,29,"Lunes de Pascua"),
            (5,1,"Fiesta del Trabajo"), (10,12,"Fiesta Nacional"), (11,1,"Todos los Santos"),
            (12,6,"Constitución"), (12,8,"Inmaculada"), (12,25,"Navidad")
        ];
        foreach (var f in comunes)
            empresa.Festivos.Add(new(Guid.NewGuid().ToString("N"), new(2027,f.Mes,f.Dia), f.Nombre, null));
        (string Municipio,int Mes,int Dia,string Nombre)[] locales =
        [
            ("Palma",1,20,"Sant Sebastià"), ("Palma",6,24,"Sant Joan"),
            ("Inca",7,30,"Sant Abdó i Sant Senén"), ("Inca",11,19,"Divendres Bo"),
            ("Manacor",3,30,"Festivo local"), ("Manacor",12,7,"Festivo local")
        ];
        foreach (var f in locales)
            empresa.Festivos.Add(new(Guid.NewGuid().ToString("N"),new(2027,f.Mes,f.Dia),f.Nombre,f.Municipio));
        if (!demo) return empresa;
        empresa.CalendariosValidados.Add(2027);
        empresa.Sucursales.AddRange([new("palma","Palma","Palma",2), new("inca","Inca","Inca",1), new("manacor","Manacor","Manacor",2)]);
        (string Id,string Nombre,string Apellido,string Sucursal,string Departamento)[] empleados =
        [
            ("ana","Ana","Vidal","palma","Administración"), ("luis","Luis","Soler","palma","Almacén"),
            ("marta","Marta","Riera","palma","Ventas"), ("pablo","Pablo","Marín","inca","Reparto"),
            ("elena","Elena","Costa","inca","Administración"), ("clara","Clara","Bosch","manacor","Compras")
        ];
        foreach (var e in empleados)
        {
            var email = $"{e.Id}@agromar.example";
            empresa.Empleados.Add(new(e.Id,e.Nombre,e.Apellido,seguridad.Proteger($"FICT-{e.Id.ToUpperInvariant()}"),email,e.Sucursal,e.Departamento));
            empresa.Cuentas.Add(new($"cuenta-{e.Id}",e.Id,email,seguridad.Hash(claveEmpleados!),Rol.Empleado));
            empresa.Asignaciones.Add(new(e.Id,2027,22));
        }
        empresa.Incompatibilidades.Add(new("regla-demo","ana","luis"));
        var ahora = reloj.GetUtcNow().UtcDateTime;
        empresa.Solicitudes.Add(new("demo-1","ana","palma",new(2027,3,10),new(2027,3,14),
            [new(2027,3,10),new(2027,3,11),new(2027,3,12)],EstadoSolicitud.Aprobada,null,ahora,"cuenta-ana","rrhh",ahora));
        empresa.Solicitudes.Add(new("demo-2","clara","manacor",new(2027,3,1),new(2027,3,5),
            [new(2027,3,2),new(2027,3,3),new(2027,3,4),new(2027,3,5)],EstadoSolicitud.Pendiente,null,ahora,"cuenta-clara"));
        return empresa;
    }
}
