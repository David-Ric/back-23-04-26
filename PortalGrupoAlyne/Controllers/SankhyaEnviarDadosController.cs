using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PortalGrupoAlyne.Model.Dtos.Sankhya;
using PortalGrupoAlyne.Services;

namespace PortalGrupoAlyne.Controllers
{
  //  [Authorize]
    [Route("api/Sankhya")]
    [ApiController]
    public class SankhyaEnviarDadosController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly IEmailEnvioNotificacaoService _notificacaoService;

        public SankhyaEnviarDadosController(IConfiguration configuration, IEmailEnvioNotificacaoService notificacaoService)
        {
            _configuration = configuration;
            _notificacaoService = notificacaoService;
        }

        [HttpPost("EnviarDados")]
        [ApiExplorerSettings(IgnoreApi = true)]
        [AllowAnonymous]
        public async Task<ActionResult<string>> Processar([FromBody] PedidoVendaRequest pedido)
        {
            var response = await SankhyaEnviarDadosService.processarPedido(_configuration, pedido);
            var responseStr = response?.ToString() ?? "";
            if (!string.Equals(responseStr, "Sucesso", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _notificacaoService.NotificarFalhaPedidoSankhyaAsync(
                        pedido?.CabecalhoPedidoVenda?.PalmPV ?? "",
                        pedido?.CabecalhoPedidoVenda?.VendedorId ?? 0,
                        pedido?.CabecalhoPedidoVenda?.ParceiroId ?? 0,
                        responseStr);
                }
                catch
                {
                }
            }
            return Ok(new { response });
        }

    }
}
