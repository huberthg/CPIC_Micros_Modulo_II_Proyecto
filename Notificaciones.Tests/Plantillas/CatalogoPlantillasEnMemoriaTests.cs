using TemplateService.gRPC.Plantillas;

namespace Notificaciones.Tests.Plantillas;

public class CatalogoPlantillasEnMemoriaTests
{
    private readonly CatalogoPlantillasEnMemoria _catalogo = new();

    [Theory]
    [InlineData("ORDER_SHIPPED", "EMAIL")]
    [InlineData("ORDER_SHIPPED", "SMS")]
    [InlineData("ORDER_CANCELLED", "EMAIL")]
    [InlineData("ORDER_CANCELLED", "SMS")]
    public void Tiene_plantilla_para_cada_tipo_y_canal(string tipo, string canal) =>
        Assert.NotNull(_catalogo.Buscar(tipo, canal));

    [Fact]
    public void Busca_sin_distinguir_mayusculas() =>
        Assert.NotNull(_catalogo.Buscar("order_shipped", "email"));

    [Fact]
    public void El_sms_no_lleva_asunto() =>
        Assert.Empty(_catalogo.Buscar("ORDER_SHIPPED", "SMS")!.Asunto);

    [Fact]
    public void Devuelve_null_si_no_existe() =>
        Assert.Null(_catalogo.Buscar("NO_EXISTE", "EMAIL"));
}
