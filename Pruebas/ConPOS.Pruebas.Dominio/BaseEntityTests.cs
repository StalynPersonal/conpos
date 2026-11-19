using ConPOS.Comun.Dominio.Comun;

namespace ConPOS.Pruebas.Dominio;

public sealed class BaseEntityTests
{
    private sealed class EntidadPrueba : BaseEntity
    {
        public EntidadPrueba() { }
        public EntidadPrueba(Guid id) : base(id) { }
    }

    [Fact]
    public void El_identificador_es_un_uuid_version_7()
    {
        var entidad = new EntidadPrueba();

        Assert.NotEqual(Guid.Empty, entidad.Id);
        Assert.Equal(7, entidad.Id.Version);
    }

    [Fact]
    public void Las_entidades_nuevas_tienen_identificadores_distintos()
    {
        var ids = Enumerable.Range(0, 1000).Select(_ => new EntidadPrueba().Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void No_acepta_un_identificador_vacio()
    {
        Assert.Throws<ArgumentException>(() => new EntidadPrueba(Guid.Empty));
    }
}
