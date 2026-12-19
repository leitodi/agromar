using Agromar.Aplicacion;
using Agromar.Dominio;
using MongoDB.Driver;

namespace Agromar.Infraestructura;

public sealed class RepositorioMongo(IMongoDatabase baseDatos) : IRepositorioEmpresa
{
    private readonly IMongoCollection<Empresa> empresas = baseDatos.GetCollection<Empresa>("empresa");

    public async Task InicializarAsync(Func<Empresa> crear, CancellationToken ct)
    {
        if (await empresas.Find(x => x.Id == "AGROMAR").AnyAsync(ct)) return;
        try { await empresas.InsertOneAsync(crear(), cancellationToken: ct); }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey) { }
    }

    public async Task<Empresa> LeerAsync(CancellationToken ct) =>
        await empresas.Find(x => x.Id == "AGROMAR").FirstOrDefaultAsync(ct)
        ?? throw new InvalidOperationException("La empresa no esta inicializada.");

    public async Task<bool> GuardarAsync(Empresa empresa, long revision, CancellationToken ct)
    {
        empresa.Revision = revision + 1;
        var resultado = await empresas.ReplaceOneAsync(x => x.Id == empresa.Id && x.Revision == revision, empresa, cancellationToken: ct);
        return resultado.ModifiedCount == 1;
    }
}
