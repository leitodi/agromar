# Agromar · Gestión de vacaciones

Aplicación independiente de una sola empresa. El portal es la fuente de las solicitudes. El chatbot de WhatsApp envía un enlace genérico al portal, donde cada trabajador inicia sesión.

## Desarrollo local

Requisitos: .NET 10, Node 24, npm y MongoDB 8 (o Docker).

Desde esta carpeta:

```powershell
docker compose up -d mongo
dotnet run --project backend/Agromar.Api
```

En otra terminal:

```powershell
cd frontend
npm.cmd ci
npm.cmd start
```

Abrir http://localhost:4300. La API escucha en localhost:5067. MongoDB de desarrollo utiliza el puerto 27028 y la base `agromar_desarrollo`. Los datos son ficticios.

| Perfil | Correo | Contraseña de demostración |
|---|---|---|
| RRHH | rrhh@agromar.example | Agromar-Demo-2027! |
| Empleado | ana@agromar.example | Agromar-Demo-2027! |
| Empleado | luis@agromar.example | Agromar-Demo-2027! |
| Empleado | clara@agromar.example | Agromar-Demo-2027! |

Se puede consultar la demo de 2027 y el almanaque de marzo. El año de solicitudes debe estar validado por RRHH. En producción el sembrado de empleados ficticios se desactiva y RRHH se crea mediante `AGROMAR_ADMIN_EMAIL` y `AGROMAR_ADMIN_PASSWORD` (mínimo 12 caracteres). Cambia la contraseña desde el portal.

La prueba HTTP de `backend/pruebas/VerificarFlujo.ps1` utiliza una base de demostración recién inicializada y fechas de marzo de 2027 todavía futuras. Crea y resuelve solicitudes ficticias. Se verificó con una instancia temporal de MongoDB independiente de la base de desarrollo.

## Arquitectura y reglas

- `backend/Agromar.Dominio`: entidades y reglas de negocio.
- `backend/Agromar.Aplicacion`: casos de uso y contratos.
- `backend/Agromar.Infraestructura`: almacenamiento Mongo, hash de contraseñas y protección de documentos.
- `backend/Agromar.Api`: HTTP, sesiones, autorización y webhook.
- `frontend`: Angular, interfaz adaptada a móvil.

Para la primera versión de una sola empresa, un documento Mongo contiene la empresa, sus cuentas, sucursales, asignaciones anuales, empleados, reglas, días festivos, solicitudes y auditoría. Una revisión atómica evita que solicitudes simultáneas sobrepasen el saldo o las restricciones. El documento tiene el límite BSON de 16 MB; se deberá migrar a colecciones con transacciones antes de alcanzar ese tamaño, especialmente por el crecimiento del historial.

Las solicitudes pendientes reservan saldo y capacidad. La aprobación conserva la reserva, el rechazo o anulación la libera. Solo se cuentan días hábiles, fechas inclusivas y feriados de la sede. Las incompatibilidades son recíprocas. Se separan días disfrutados, aprobados futuros, pendientes y disponibles por año. Los registros conservan quién tomó la decisión y la fecha UTC. La fecha operativa corresponde a Europe/Madrid.

Festivos 2027 precargados a partir del [calendario del Govern de les Illes Balears](https://www.caib.es/sites/calendarilaboral/es/aao_2027/). RRHH debe comprobar y validar los calendarios laborales aplicables a cada municipio, y definir el saldo según el convenio y las condiciones de cada empleado. Los 22 días son un ejemplo de prueba. Las exportaciones a Google Calendar y .ics son acciones del empleado para sus vacaciones aprobadas.

## WhatsApp

RRHH puede compartir el enlace desde la web. Cuando el portal esté publicado con HTTPS, el chatbot opcional de WhatsApp Cloud API puede entregar ese mismo enlace automáticamente. No requiere IA ni solicita DNI por chat. Los empleados deben iniciar sesión en la web.

Configurar por variables de entorno privadas del backend:

- `WhatsApp__UrlPortal`: URL HTTPS pública del portal de Agromar.
- `WhatsApp__IdNumero`: ID del número en Meta.
- `WhatsApp__TokenAcceso`: token de acceso.
- `WhatsApp__SecretoApp`: secreto de la aplicación.
- `WhatsApp__TokenVerificacion`: token elegido para verificar el webhook.
- `WhatsApp__VersionGraph`: una versión activa de Graph API configurada en Meta.

Registrar `https://[dominio-del-portal]/api/whatsapp/webhook`, suscribir los eventos de mensajes y verificar la cuenta. El webhook comprueba la firma y reserva cada id de mensaje en Mongo para evitar duplicados concurrentes. Los errores de entrega se pueden reintentar. La entrega real queda pendiente de disponer de una cuenta autorizada. [Documentación de Meta](https://developers.facebook.com/documentation/business-messaging/whatsapp/overview).

## Producción

El entorno de demostración en servidor utiliza `infraestructura/compose.demo.yml`. La configuración del despliegue automático y los secretos necesarios están en [infraestructura/README.md](infraestructura/README.md). La demo remota utiliza datos ficticios y credenciales privadas propias; los accesos rápidos de localhost quedan deshabilitados.

Publicar frontend y API bajo el mismo origen HTTPS, enrutar `/api` al backend. Configurar `ASPNETCORE_ENVIRONMENT=Production`, `Mongo__Conexion` y `Mongo__BaseDatos` propios de Agromar. Persistir y restringir el acceso al directorio de claves de Data Protection (`Agromar__RutaClaves`), respaldarlo junto con la base cifrada y configurar autenticación y copias de seguridad de MongoDB. No reutilizar las credenciales de demostración.
