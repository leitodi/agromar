using Agromar.Aplicacion;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

namespace Agromar.Infraestructura;

public sealed class CuentasSeguras(IDataProtectionProvider proteccion) : ICuentasSeguras
{
    private readonly IDataProtector documentos = proteccion.CreateProtector("Agromar.Documentos.v1");
    private readonly PasswordHasher<string> claves = new();
    public string Hash(string clave) => claves.HashPassword("Agromar", clave);
    public bool Verificar(string hash, string clave) =>
        claves.VerifyHashedPassword("Agromar", hash, clave) != PasswordVerificationResult.Failed;
    public string Proteger(string texto) => documentos.Protect(texto);
    public string Descifrar(string texto) => documentos.Unprotect(texto);
}
