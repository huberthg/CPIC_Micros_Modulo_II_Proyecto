using TemplateService.gRPC.Plantillas;

namespace Notificaciones.Tests.Plantillas;

public class RenderizadorPlantillasTests
{
    private static readonly Plantilla Molde = new("Pedido {order_id}", "Hola {name}, pedido {order_id}.");

    [Fact]
    public void Reemplaza_los_marcadores_en_asunto_y_cuerpo()
    {
        var parametros = new Dictionary<string, string> { ["order_id"] = "1001", ["name"] = "Ana" };

        var texto = RenderizadorPlantillas.Renderizar(Molde, parametros);

        Assert.Equal("Pedido 1001", texto.Asunto);
        Assert.Equal("Hola Ana, pedido 1001.", texto.Cuerpo);
    }

    [Fact]
    public void Informa_todos_los_parametros_faltantes()
    {
        var ex = Assert.Throws<ParametrosFaltantesException>(
            () => RenderizadorPlantillas.Renderizar(Molde, new Dictionary<string, string>()));

        Assert.Equal(["order_id", "name"], ex.Faltantes);
    }

    [Fact]
    public void Un_valor_vacio_cuenta_como_faltante()
    {
        var parametros = new Dictionary<string, string> { ["order_id"] = "1001", ["name"] = "  " };

        var ex = Assert.Throws<ParametrosFaltantesException>(() => RenderizadorPlantillas.Renderizar(Molde, parametros));

        Assert.Equal(["name"], ex.Faltantes);
    }

    [Fact]
    public void Ignora_los_parametros_que_el_molde_no_usa()
    {
        var parametros = new Dictionary<string, string> { ["order_id"] = "7", ["name"] = "Ana", ["extra"] = "x" };

        var texto = RenderizadorPlantillas.Renderizar(Molde, parametros);

        Assert.Equal("Hola Ana, pedido 7.", texto.Cuerpo);
    }
}
