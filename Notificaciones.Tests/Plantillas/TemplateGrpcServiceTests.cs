using ECommerceGRPC.Templates;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;
using TemplateService.gRPC.Plantillas;
using TemplateService.gRPC.Services;

namespace Notificaciones.Tests.Plantillas;

public class TemplateGrpcServiceTests
{
    private readonly TemplateGrpcService _servicio =
        new(new CatalogoPlantillasEnMemoria(), NullLogger<TemplateGrpcService>.Instance);

    private static RenderTemplateRequest Peticion(string tipo, string canal, params (string, string)[] parametros)
    {
        var request = new RenderTemplateRequest { Type = tipo, Channel = canal };
        foreach (var (clave, valor) in parametros)
            request.Parameters[clave] = valor;
        return request;
    }

    private static async Task<StatusCode> CodigoDe(Func<Task> accion) =>
        (await Assert.ThrowsAsync<RpcException>(accion)).StatusCode;

    [Fact]
    public async Task Arma_el_correo_con_asunto_y_cuerpo()
    {
        var respuesta = await _servicio.RenderTemplate(
            Peticion("ORDER_SHIPPED", "EMAIL", ("order_id", "1001"), ("name", "Ana")), null!);

        Assert.Equal("Tu pedido 1001 va en camino", respuesta.Subject);
        Assert.Equal("Hola Ana, tu pedido 1001 ya salió. Te avisaremos cuando llegue.", respuesta.Body);
    }

    [Fact]
    public async Task El_sms_sale_sin_asunto()
    {
        var respuesta = await _servicio.RenderTemplate(
            Peticion("ORDER_SHIPPED", "SMS", ("order_id", "1001"), ("name", "Ana")), null!);

        Assert.Equal("", respuesta.Subject);
        Assert.Equal("Pedido 1001 en camino, Ana.", respuesta.Body);
    }

    [Theory]
    [InlineData("", "EMAIL")]
    [InlineData("ORDER_SHIPPED", "")]
    public async Task Tipo_o_canal_vacios_son_InvalidArgument(string tipo, string canal) =>
        Assert.Equal(StatusCode.InvalidArgument,
            await CodigoDe(() => _servicio.RenderTemplate(Peticion(tipo, canal), null!)));

    [Fact]
    public async Task Una_combinacion_sin_plantilla_es_NotFound() =>
        Assert.Equal(StatusCode.NotFound,
            await CodigoDe(() => _servicio.RenderTemplate(Peticion("NO_EXISTE", "EMAIL"), null!)));

    [Fact]
    public async Task Faltan_parametros_es_InvalidArgument() =>
        Assert.Equal(StatusCode.InvalidArgument,
            await CodigoDe(() => _servicio.RenderTemplate(Peticion("ORDER_SHIPPED", "EMAIL", ("order_id", "1")), null!)));
}
