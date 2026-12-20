param([string]$Api = 'http://localhost:5067')
$ErrorActionPreference = 'Stop'

function Ingresar([string]$correo) {
    $sesion = New-Object Microsoft.PowerShell.Commands.WebRequestSession
    Invoke-WebRequest "$Api/api/sesion/csrf" -WebSession $sesion -UseBasicParsing | Out-Null
    $token = $sesion.Cookies.GetCookies([uri]$Api)['XSRF-TOKEN'].Value
    Invoke-RestMethod "$Api/api/sesion/ingresar" -Method Post -WebSession $sesion -Headers @{'X-XSRF-TOKEN'=$token} -ContentType 'application/json' -Body (@{correo=$correo;clave='Agromar-Demo-2027!'} | ConvertTo-Json) | Out-Null
    Invoke-WebRequest "$Api/api/sesion/csrf" -WebSession $sesion -UseBasicParsing | Out-Null
    return $sesion
}
function Operar($sesion, [string]$ruta, $datos, [string]$metodo='Post') {
    $token = $sesion.Cookies.GetCookies([uri]$Api)['XSRF-TOKEN'].Value
    Invoke-RestMethod "$Api/api/$ruta" -Method $metodo -WebSession $sesion -Headers @{'X-XSRF-TOKEN'=$token} -ContentType 'application/json' -Body ($datos | ConvertTo-Json)
}
function Comprobar($condicion, [string]$mensaje) {
    if (!$condicion) { throw $mensaje }
}
function Bloqueado($sesion, [string]$ruta, $datos) {
    try { Operar $sesion $ruta $datos | Out-Null }
    catch {
        if ([int]$_.Exception.Response.StatusCode -eq 409) { return }
        throw
    }
    throw 'Se esperaba un conflicto HTTP 409.'
}

$rrhh = Ingresar 'rrhh@agromar.example'
$ana = Ingresar 'ana@agromar.example'
$luis = Ingresar 'luis@agromar.example'
$panel = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $ana
Comprobar ($panel.empleados.Count -eq 1) 'Un empleado pudo consultar la plantilla.'
Comprobar ($panel.empleados[0].saldo.disponibles -eq 19) 'Saldo inicial incorrecto.'
$panelLuis = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $luis
$vacaciones = $panelLuis.almanaque.vacaciones
Comprobar ($vacaciones.Count -eq 1 -and $vacaciones[0].nombreEmpleado -eq 'Ana Vidal' -and
    $vacaciones[0].departamento -eq $panel.empleados[0].departamento -and $vacaciones[0].sucursal -eq 'Palma') 'Datos incorrectos en el almanaque de Palma.'
$panelRRHH = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $rrhh
Comprobar ($panelRRHH.almanaque.vacaciones.Count -eq 1) 'El almanaque incluye vacaciones pendientes.'
Bloqueado $luis 'solicitudes' @{desde='2027-03-10';hasta='2027-03-12'}
$previa = Operar $ana 'solicitudes/previsualizar' @{desde='2027-03-01';hasta='2027-03-05'}
Comprobar ($previa.diasHabiles.Count -eq 4) 'El festivo de Baleares no fue descontado.'
$id = Operar $ana 'solicitudes' @{desde='2027-03-01';hasta='2027-03-05'}
$panel = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $ana
Comprobar ($panel.empleados[0].saldo.disponibles -eq 15) 'No se reservó el saldo pendiente.'
Operar $rrhh "solicitudes/$id/decision" @{estado='Aprobada'} | Out-Null
$panel = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $ana
Comprobar ($panel.empleados[0].saldo.disponibles -eq 15) 'La aprobación descontó el saldo dos veces.'
$ics = Invoke-WebRequest "$Api/api/solicitudes/$id/calendario.ics" -WebSession $ana -UseBasicParsing
Comprobar ($ics.StatusCode -eq 200) 'Falló la exportación de calendario.'
Operar $rrhh "solicitudes/$id/decision" @{estado='Anulada'} | Out-Null
$panel = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $ana
Comprobar ($panel.empleados[0].saldo.disponibles -eq 19) 'La anulación no liberó el saldo.'
$pablo = Ingresar 'pablo@agromar.example'
$elena = Ingresar 'elena@agromar.example'
$panelInca = Invoke-RestMethod "$Api/api/panel?anio=2027" -WebSession $pablo
Comprobar ($panelInca.almanaque.vacaciones.Count -eq 0) 'Se mostraron vacaciones de otra sucursal.'
$idInca = Operar $pablo 'solicitudes' @{desde='2027-03-15';hasta='2027-03-16'}
Bloqueado $elena 'solicitudes' @{desde='2027-03-15';hasta='2027-03-16'}
Bloqueado $pablo 'solicitudes' @{desde='2027-03-15';hasta='2027-03-16'}
Operar $rrhh "solicitudes/$idInca/decision" @{estado='Rechazada';motivo='Prueba ficticia'} | Out-Null
$idElena = Operar $elena 'solicitudes' @{desde='2027-03-15';hasta='2027-03-16'}
Comprobar (![string]::IsNullOrWhiteSpace($idElena)) 'La capacidad no se liberó después del rechazo.'
Write-Output 'Flujo de solicitudes, saldo, incompatibilidad, capacidad, autorización, festivos y exportación: correcto.'
