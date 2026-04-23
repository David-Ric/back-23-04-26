using AutoMapper;
using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using PortalGrupoAlyne.Model;
using PortalGrupoAlyne.Model.Dtos;
using PortalGrupoAlyne.Model.Dtos.Sankhya;
using PortalGrupoAlyne.Services;

namespace PortalGrupoAlyne.Controllers
{
  //  [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class CabecalhoPedidoVendaController : ControllerBase
    {
        private readonly DataContext _context;
        private IMapper _mapper;
        private readonly ICabecalhoPedidoVendaService _cabecalhoPedidoVendaService;
        private readonly IConfiguration _configuration;
        public CabecalhoPedidoVendaController(DataContext context, IMapper mapper, ICabecalhoPedidoVendaService cabecalhoPedidoVendaService, IConfiguration configuration)
        {
            _cabecalhoPedidoVendaService = cabecalhoPedidoVendaService;
            _context = context;
            _mapper = mapper;
            _configuration = configuration;
        }

        private static string? NormalizarStatus(string? status)
        {
            var s = status?.Trim();
            if (string.IsNullOrWhiteSpace(s)) return s;
            if (string.Equals(s, "Processar", StringComparison.OrdinalIgnoreCase)) return "AProcessar";
            if (string.Equals(s, "Falha no Envio", StringComparison.OrdinalIgnoreCase)) return "Falhou";
            return s;
        }

        public class NovoPedidoVendaRequest
        {
            public PortalGrupoAlyne.Model.CabecalhoPedidoVenda CabecalhoPedidoVenda { get; set; } = null!;
            public List<PortalGrupoAlyne.Model.ItemPedidoVenda> ItensPedidoVenda { get; set; } = new();
            public bool Envio { get; set; }
        }

        [HttpPost("envio")]
        public async Task<ActionResult> Envio([FromBody] NovoPedidoVendaRequest request)
        {
            if (request == null || request.CabecalhoPedidoVenda == null)
            {
                return BadRequest("Cabeçalho é obrigatório.");
            }

            var cabecalho = request.CabecalhoPedidoVenda;
            var itens = request.ItensPedidoVenda ?? new List<PortalGrupoAlyne.Model.ItemPedidoVenda>();
            cabecalho.Status = NormalizarStatus(cabecalho.Status);

            if (string.IsNullOrWhiteSpace(cabecalho.PalMPV))
            {
                return BadRequest("PalMPV é obrigatório.");
            }

            if (cabecalho.Valor <= 0)
            {
                return BadRequest("O Valor do Pedido não pode ser igual a zero.");
            }

            var itensNormalizados = itens
                .Where(i => i != null)
                .GroupBy(i => i.ProdutoId)
                .Select(g => g.Last())
                .ToList();

            var vendedorIdPedido = cabecalho.VendedorId;
            if (vendedorIdPedido <= 0)
            {
                vendedorIdPedido = itensNormalizados.Select(i => i.VendedorId).FirstOrDefault(id => id > 0);
            }
            if (vendedorIdPedido <= 0)
            {
                return BadRequest("VendedorId é obrigatório.");
            }

            var vendedorExiste = await _context.Vendedor.AsNoTracking().AnyAsync(v => v.Id == vendedorIdPedido);
            if (!vendedorExiste)
            {
                return BadRequest($"Vendedor {vendedorIdPedido} não encontrado. Atualize o cadastro de vendedores e tente novamente.");
            }

            cabecalho.VendedorId = vendedorIdPedido;

            foreach (var item in itensNormalizados)
            {
                item.PalMPV = cabecalho.PalMPV;
                item.VendedorId = vendedorIdPedido;
                if (string.IsNullOrWhiteSpace(item.Inativo))
                {
                    item.Inativo = "N";
                }
                item.Produto = null;
                item.Vendedor = null;
            }

            var itensAtivosCount = itensNormalizados.Count(i => !string.Equals(i.Inativo, "S", StringComparison.OrdinalIgnoreCase));
            cabecalho.Quant_Itens = itensAtivosCount;

            PortalGrupoAlyne.Model.CabecalhoPedidoVenda cabecalhoFinal;

            var strategy = _context.Database.CreateExecutionStrategy();
            await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    var produtoIds = itensNormalizados.Select(i => i.ProdutoId).Distinct().ToList();
                    var itensExistentes = !produtoIds.Any()
                        ? new List<PortalGrupoAlyne.Model.ItemPedidoVenda>()
                        : await _context.ItemPedidoVenda
                            .Where(i => i.PalMPV == cabecalho.PalMPV && produtoIds.Contains(i.ProdutoId))
                            .ToListAsync();

                    var itensExistentesPorProduto = itensExistentes.ToDictionary(i => i.ProdutoId, i => i);

                    foreach (var item in itensNormalizados)
                    {
                        if (itensExistentesPorProduto.TryGetValue(item.ProdutoId, out var itemDb))
                        {
                            itemDb.Filial = item.Filial;
                            itemDb.VendedorId = vendedorIdPedido;
                            itemDb.Quant = item.Quant;
                            itemDb.ValUnit = item.ValUnit;
                            itemDb.ValTotal = item.ValTotal;
                            itemDb.Baixado = item.Baixado;
                            itemDb.Inativo = item.Inativo;
                        }
                        else
                        {
                            item.Id = 0;
                            _context.ItemPedidoVenda.Add(item);
                        }
                    }

                    if (produtoIds.Any())
                    {
                        var itensParaInativar = await _context.ItemPedidoVenda
                            .Where(i => i.PalMPV == cabecalho.PalMPV && !produtoIds.Contains(i.ProdutoId) && (i.Inativo == null || i.Inativo != "S"))
                            .ToListAsync();

                        foreach (var it in itensParaInativar)
                        {
                            it.Inativo = "S";
                        }
                    }

                    await _context.SaveChangesAsync();

                    var cabecalhoExistente = await _context.CabecalhoPedidoVenda.FirstOrDefaultAsync(p => p.PalMPV == cabecalho.PalMPV);
                    if (cabecalhoExistente != null)
                    {
                        cabecalhoExistente.Data = cabecalho.Data;
                        cabecalhoExistente.DataEntrega = cabecalho.DataEntrega;
                        cabecalhoExistente.Filial = cabecalho.Filial;
                        cabecalhoExistente.Observacao = cabecalho.Observacao;
                        cabecalhoExistente.ParceiroId = cabecalho.ParceiroId;
                        cabecalhoExistente.pedido = cabecalho.pedido;
                        cabecalhoExistente.Status = cabecalho.Status;
                        cabecalhoExistente.TipPed = cabecalho.TipPed;
                        cabecalhoExistente.TipoNegociacaoId = cabecalho.TipoNegociacaoId;
                        cabecalhoExistente.Valor = cabecalho.Valor;
                        cabecalhoExistente.VendedorId = cabecalho.VendedorId;
                        cabecalhoExistente.Ativo = cabecalho.Ativo;
                        cabecalhoExistente.Versao = cabecalho.Versao;
                        cabecalhoExistente.Quant_Itens = cabecalho.Quant_Itens;
                        cabecalhoExistente.Log_Envio = cabecalho.Log_Envio;
                        cabecalhoFinal = cabecalhoExistente;
                    }
                    else
                    {
                        cabecalho.Vendedor = null;
                        cabecalho.TipoNegociacao = null;
                        cabecalho.Itens = null;
                        if (string.IsNullOrWhiteSpace(cabecalho.Ativo))
                        {
                            cabecalho.Ativo = "S";
                        }
                        if (string.IsNullOrWhiteSpace(cabecalho.Status))
                        {
                            cabecalho.Status = "Não Enviado";
                        }

                        _context.CabecalhoPedidoVenda.Add(cabecalho);
                        cabecalhoFinal = cabecalho;
                    }

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            });

            if (request.Envio)
            {
                cabecalhoFinal = await _context.CabecalhoPedidoVenda.FirstAsync(p => p.PalMPV == cabecalho.PalMPV);
                cabecalhoFinal.Status = "AProcessar";
                cabecalhoFinal.Log_Envio = null;
                await _context.SaveChangesAsync();
            }
            else
            {
                cabecalhoFinal = await _context.CabecalhoPedidoVenda.FirstAsync(p => p.PalMPV == cabecalho.PalMPV);
                cabecalhoFinal.Status = "Não Enviado";
                await _context.SaveChangesAsync();
            }

            return Ok(new
            {
                message = "Operação concluída com sucesso.",
                palmpv = cabecalhoFinal.PalMPV,
                status = cabecalhoFinal.Status,
                pedido = cabecalhoFinal.pedido,
                logEnvio = cabecalhoFinal.Log_Envio
            });
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromServices] DataContext context,
            [FromQuery] int pagina,
             [FromQuery] int totalpagina
            )
        {
            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e => e.Ativo == "S");

            var total = await query.CountAsync();
            var data = await query
                .Include("Vendedor")
                .Include("TipoNegociacao")
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new
            {
                total,
                data = data
            });
        }


        [HttpGet("ultimos/vendedor")]
        public async Task<IActionResult> Get05ultumos([FromServices] DataContext context, [FromQuery] int codVendedor)
        {
            var cabecalho = await context.CabecalhoPedidoVenda
                .Where(e => e.VendedorId == codVendedor && e.Ativo == "S")
                .OrderByDescending(e => e.Data)
                .Take(60)
                .Include("Vendedor")
                .Include("TipoNegociacao")
                .AsNoTracking()
                .ToListAsync();

            var palMPVs = cabecalho.Select(c => c.PalMPV); 

            var itens = await context.ItemPedidoVenda
                .Where(item => palMPVs.Contains(item.PalMPV)) 
                .Include("Produto")
                .AsNoTracking()
                .ToListAsync();

            var totalCabecalho = cabecalho.Count();

            return Ok(new
            {
                totalCabecalho,
                cabecalho,
                itens
            });
        }

        [HttpGet("ultimos3/vendedor-parceiro")]
        public async Task<IActionResult> GetUltimos03VendedorParceiro(
            [FromServices] DataContext context,
            [FromQuery] int codVendedor,
            [FromQuery] int codParceiro
        )
        {
            if (codVendedor <= 0 || codParceiro <= 0)
            {
                return Ok(new { total = 0, data = Array.Empty<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>() });
            }

            var data = await context.CabecalhoPedidoVenda
                .Where(e =>
                    e.VendedorId == codVendedor &&
                    e.ParceiroId == codParceiro &&
                    e.Ativo == "S" &&
                    e.Status == "Enviado"
                )
                .OrderByDescending(e => e.Data)
                .Take(3)
                .AsNoTracking()
                .ToListAsync();

            return Ok(new { total = data.Count, data });
        }

        [HttpGet("Processar")]
        public async Task<IActionResult> GetAllProcessar([FromServices] DataContext context,
         [FromQuery] int pagina,
          [FromQuery] int totalpagina

         )
        {

            var data = await context.CabecalhoPedidoVenda
                .Where(e =>
                    e.Ativo == "S" &&
                    (e.Status == "AProcessar" || e.Status == "EmEnvio" || e.Status == "Processar")
                )
                .OrderByDescending(e => e.Id)
                //.Include("Vendedor")
                //.Include("TipoNegociacao")
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
            var total = data.Count();
            return Ok(new
            {
                total,
                data = data
            });
        }
        [HttpGet("Processar/Vendedor")]
        public async Task<IActionResult> GetProcessarVend([FromServices] DataContext context,
         [FromQuery] int pagina,
          [FromQuery] int totalpagina,
          [FromQuery] int codVendedor

         )
        {

            var data = await context.CabecalhoPedidoVenda
                .Where(e =>
                    e.VendedorId == codVendedor &&
                    e.Ativo == "S" &&
                    (e.Status == "AProcessar" || e.Status == "EmEnvio" || e.Status == "Processar")
                )
                .OrderByDescending(e => e.Id)
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
            var total = data.Count();
            return Ok(new
            {
                total,
                data = data
            });
        }
        [HttpGet("Processar/Cliente")]
        public async Task<IActionResult> GetProcessarCliente([FromServices] DataContext context,
         [FromQuery] int pagina,
          [FromQuery] int totalpagina,
          [FromQuery] int codCliente

         )
        {

            var data = await context.CabecalhoPedidoVenda
                .Where(e =>
                    e.ParceiroId == codCliente &&
                    e.Ativo == "S" &&
                    (e.Status == "AProcessar" || e.Status == "EmEnvio" || e.Status == "Processar")
                )
                .OrderByDescending(e => e.Id)
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
            var total = data.Count();
            return Ok(new
            {
                total,
                data = data
            });
        }

        [HttpGet("Processar/PalMPV")]
        public async Task<IActionResult> GetProcessarPalMPV([FromServices] DataContext context,
         [FromQuery] int pagina,
          [FromQuery] int totalpagina,
          [FromQuery] string palm

         )
        {

            var data = await context.CabecalhoPedidoVenda
                 .Where(e =>
                    e.Ativo == "S" &&
                    e.PalMPV.ToLower().Contains(palm.ToLower()) &&
                    (e.Status == "AProcessar" || e.Status == "EmEnvio" || e.Status == "Processar")
                 )
                .OrderByDescending(e => e.Id)
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
            var total = data.Count();
            return Ok(new
            {
                total,
                data = data
            });
        }

        [HttpGet("v2/processar")]
        public async Task<IActionResult> GetAllProcessarV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e =>
                    e.Ativo == "S" &&
                    (
                        e.Status == "AProcessar" ||
                        e.Status == "EmEnvio" ||
                        e.Status == "Processar"
                    )
                );

            var total = await query.CountAsync();
            var data = await query
                .OrderByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        [HttpGet("v2/processar/vendedor")]
        public async Task<IActionResult> GetProcessarVendV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] int codVendedor,
            [FromQuery] int codParceiro = 0,
            [FromQuery] bool somenteAtivos = false
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e =>
                    e.VendedorId == codVendedor &&
                    e.Ativo == "S" &&
                    (
                        e.Status == "AProcessar" ||
                        e.Status == "EmEnvio" ||
                        e.Status == "Processar"
                    )
                );

            if (codParceiro > 0)
            {
                query = query.Where(e => e.ParceiroId == codParceiro);
            }

            _ = somenteAtivos;

            var total = await query.CountAsync();
            var data = await query
                .OrderByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        [HttpGet("v2/processar/cliente")]
        public async Task<IActionResult> GetProcessarClienteV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] int codCliente
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e =>
                    e.ParceiroId == codCliente &&
                    e.Ativo == "S" &&
                    (
                        e.Status == "AProcessar" ||
                        e.Status == "EmEnvio" ||
                        e.Status == "Processar"
                    )
                );

            var total = await query.CountAsync();
            var data = await query
                .OrderByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        [HttpGet("v2/processar/palmpv")]
        public async Task<IActionResult> GetProcessarPalMPVV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] string palm
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            palm = palm ?? "";
            var palmLower = palm.ToLower();

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e =>
                    e.PalMPV.ToLower().Contains(palmLower) &&
                    e.Ativo == "S" &&
                    (
                        e.Status == "AProcessar" ||
                        e.Status == "EmEnvio" ||
                        e.Status == "Processar"
                    )
                );

            var total = await query.CountAsync();
            var data = await query
                .OrderByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }



        [HttpGet("filter/vendedor")]
        public async Task<IActionResult> GetAllFilterCleinteEmpresa([FromServices] DataContext context,
          [FromQuery] int pagina,
           [FromQuery] int totalpagina,
           [FromQuery] int codVendedor

          )
        {

            var data = await context.CabecalhoPedidoVenda
                .Where(e => e.VendedorId == codVendedor && e.Ativo == "S")
                .OrderBy(e => e.Id)
                .Include("Vendedor")
                .Include("TipoNegociacao")
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
            var total = data.Count();
            return Ok(new
            {
                total,
                data = data
            });
        }

        [HttpGet("v2/filter/vendedor")]
        public async Task<IActionResult> GetAllFilterVendedorV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] int codVendedor
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            var skip = (pagina - 1) * totalpagina;

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e => e.VendedorId == codVendedor && e.Ativo == "S");

            var total = await query.CountAsync();
            var data = await query
                .OrderByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip(skip)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        [HttpGet("v2/pendencias/vendedor")]
        public async Task<IActionResult> GetPendenciasVendedorV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] int codVendedor
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            var skip = (pagina - 1) * totalpagina;

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e =>
                    e.VendedorId == codVendedor &&
                    e.Ativo == "S" &&
                    (
                        e.Status.Trim() == "Pendente" ||
                        e.Status.Trim() == "Não Enviado" ||
                        e.Status.Trim() == "Nao Enviado"
                    )
                );

            var totalPendentes = await query.Where(e => e.Status.Trim() == "Pendente").CountAsync();
            var totalNaoEnviados = await query.Where(e => e.Status.Trim() == "Não Enviado" || e.Status.Trim() == "Nao Enviado").CountAsync();
            var total = totalPendentes + totalNaoEnviados;

            var data = await query
                .OrderBy(e => e.Status.Trim() == "Pendente" ? 0 : 1)
                .ThenByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip(skip)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new
            {
                total,
                totalPendentes,
                totalNaoEnviados,
                data
            });
        }

        [HttpGet("v2/filter/status")]
        public async Task<IActionResult> GetAllFilterPedisoStatusV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina,
            [FromQuery] int totalpagina,
            [FromQuery] int codVendedor,
            [FromQuery] int codParceiro,
            [FromQuery] string status
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            status = NormalizarStatus(status) ?? status;
            var statusNorm = (status ?? "").Trim();

            var query = context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e => e.VendedorId == codVendedor && e.Ativo == "S");

            if (codParceiro > 0)
            {
                query = query.Where(e => e.ParceiroId == codParceiro);
            }

            if (!string.IsNullOrWhiteSpace(statusNorm) && statusNorm != "todos")
            {
                query = query.Where(e => (e.Status ?? "").Trim() == statusNorm);
            }

            var total = await query.CountAsync();
            var data = await query
                .OrderBy(e => (e.Status ?? "").Trim() == "Pendente" ? 0 : 1)
                .ThenByDescending(e => e.Data)
                .ThenByDescending(e => e.Id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        private static bool IsNaoEnviadoStatus(string? status)
        {
            var s = (status ?? "").Trim();
            return string.IsNullOrWhiteSpace(s) || string.Equals(s, "Não Enviado", StringComparison.OrdinalIgnoreCase) || string.Equals(s, "Nao Enviado", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFilaStatus(string? status, string? pedido)
        {
            var s = (status ?? "").Trim();
            if (IsNaoEnviadoStatus(s)) return true;
            if (string.Equals(s, "AProcessar", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "EmEnvio", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "Falhou", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "Processar", StringComparison.OrdinalIgnoreCase)) return true;
            if (string.Equals(s, "Enviado", StringComparison.OrdinalIgnoreCase) && string.Equals((pedido ?? "").Trim(), "Aguardando", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        [HttpGet("v2/fila")]
        public async Task<IActionResult> GetFilaV2(
            [FromServices] DataContext context,
            [FromQuery] int pagina = 1,
            [FromQuery] int totalpagina = 10,
            [FromQuery] string? vendedor = null,
            [FromQuery] string? parceiro = null,
            [FromQuery] string? inicio = null,
            [FromQuery] string? fim = null
        )
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 1000) totalpagina = 1000;

            vendedor = vendedor ?? "";
            parceiro = parceiro ?? "";

            var query =
                from c in context.CabecalhoPedidoVenda.AsNoTracking()
                join v in context.Vendedor.AsNoTracking() on c.VendedorId equals v.Id into vj
                from v in vj.DefaultIfEmpty()
                join p in context.Parceiro.AsNoTracking() on c.ParceiroId equals p.id into pj
                from p in pj.DefaultIfEmpty()
                where c.Ativo == "S" &&
                      (
                          c.Status == null ||
                          (c.Status ?? "").Trim() == "" ||
                          (c.Status ?? "").Trim() == "Não Enviado" ||
                          (c.Status ?? "").Trim() == "Nao Enviado" ||
                          (c.Status ?? "").Trim() == "AProcessar" ||
                          (c.Status ?? "").Trim() == "EmEnvio" ||
                          (c.Status ?? "").Trim() == "Falhou" ||
                          (c.Status ?? "").Trim() == "Processar" ||
                          (
                              (c.Status ?? "").Trim() == "Enviado" &&
                              (c.pedido ?? "").Trim() == "Aguardando"
                          )
                      )
                select new
                {
                    id = c.Id,
                    palMPV = c.PalMPV,
                    vendedorId = c.VendedorId,
                    vendedorNome = v != null ? v.Nome : null,
                    parceiroId = c.ParceiroId,
                    parceiroNome = p != null ? (p.NomeFantasia ?? p.Nome) : null,
                    data = c.Data,
                    status = c.Status,
                    pedido = c.pedido,
                    logEnvio = c.Log_Envio
                };

            var vendTrim = vendedor.Trim();
            if (!string.IsNullOrWhiteSpace(vendTrim))
            {
                if (int.TryParse(vendTrim, out var vendId) && vendId > 0)
                {
                    query = query.Where(e => e.vendedorId == vendId);
                }
                else
                {
                    var vendLower = vendTrim.ToLower();
                    query = query.Where(e => (e.vendedorNome ?? "").ToLower().Contains(vendLower));
                }
            }

            var parcTrim = parceiro.Trim();
            if (!string.IsNullOrWhiteSpace(parcTrim))
            {
                if (int.TryParse(parcTrim, out var parcId) && parcId > 0)
                {
                    query = query.Where(e => e.parceiroId == parcId);
                }
                else
                {
                    var parcLower = parcTrim.ToLower();
                    query = query.Where(e => (e.parceiroNome ?? "").ToLower().Contains(parcLower));
                }
            }

            if (DateTime.TryParse(inicio, out var dtInicio))
            {
                query = query.Where(e => e.data >= dtInicio);
            }
            if (DateTime.TryParse(fim, out var dtFim))
            {
                query = query.Where(e => e.data <= dtFim);
            }

            var total = await query.CountAsync();

            var data = await query
                .OrderBy(e =>
                    e.status == null ||
                    (e.status ?? "").Trim() == "" ||
                    (e.status ?? "").Trim() == "Não Enviado" ||
                    (e.status ?? "").Trim() == "Nao Enviado"
                        ? 1
                        : 0)
                .ThenByDescending(e => e.data)
                .ThenByDescending(e => e.id)
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina)
                .ToListAsync();

            return Ok(new { total, data });
        }

        public class ReprocessarPedidoFilaRequest
        {
            public string PalMPV { get; set; } = "";
            public string Modo { get; set; } = "";
        }

        private static string? TryExtractPedidoFromQueryResponse(QueryResponse? resp)
        {
            if (resp == null) return null;
            if (resp.status != "1") return null;
            if (resp.responseBody.rows == null || resp.responseBody.rows.Count == 0) return null;
            var row = resp.responseBody.rows[0];
            if (row == null || row.Count == 0) return null;
            return row[0]?.ToString();
        }

        private async Task<(bool existe, string? pedido)> ConsultarAdZ38Async(string palmpv)
        {
            var pal = (palmpv ?? "").Trim();
            if (string.IsNullOrWhiteSpace(pal)) return (false, null);

            var palSql = pal.Replace("'", "''");
            var query = $"SELECT TOP 1 PEDIDO FROM AD_Z38 (NOLOCK) WHERE PALMPV = '{palSql}'";

            QueryResponse? resp = null;
            try
            {
                await SankhyaService.ExecuteWithLoginLogout(_configuration, async () =>
                {
                    resp = await SankhyaService.executeQuery(_configuration, query);
                    return "OK";
                });
            }
            catch
            {
                return (false, null);
            }

            var pedido = TryExtractPedidoFromQueryResponse(resp);
            var existe =
                resp != null &&
                resp.status == "1" &&
                resp.responseBody.rows != null &&
                resp.responseBody.rows.Count > 0;

            return (existe, pedido);
        }

        [HttpPost("v2/fila/reprocessar")]
        public async Task<IActionResult> ReprocessarFilaV2(
            [FromServices] DataContext context,
            [FromBody] ReprocessarPedidoFilaRequest request
        )
        {
            var pal = (request?.PalMPV ?? "").Trim();
            if (string.IsNullOrWhiteSpace(pal))
            {
                return BadRequest("PalMPV é obrigatório.");
            }

            var cabecalho = await context.CabecalhoPedidoVenda.FirstOrDefaultAsync(e => e.PalMPV == pal);
            if (cabecalho == null)
            {
                return NotFound("Pedido não encontrado.");
            }

            var (existe, pedidoSankhya) = await ConsultarAdZ38Async(pal);
            if (existe)
            {
                var pedidoTrim = (pedidoSankhya ?? "").Trim();
                if (!string.IsNullOrWhiteSpace(pedidoTrim) && pedidoTrim != "0")
                {
                    cabecalho.Status = "Enviado";
                    cabecalho.pedido = pedidoTrim;
                    await context.SaveChangesAsync();
                    return Ok(new
                    {
                        message = "Pedido já está no força de vendas e foi conciliado. Aguarde entrar no Portal de vendas.",
                        status = cabecalho.Status,
                        pedido = cabecalho.pedido
                    });
                }
                return Ok(new { message = "Esse pedido ja está no força de vendas, aguarde entrar no Portal de vendas" });
            }

            var agora = DateTime.Now;
            if (agora - cabecalho.Data < TimeSpan.FromHours(1))
            {
                return BadRequest("Só é possível reprocessar após 1 hora na fila.");
            }

            var modo = (request?.Modo ?? "").Trim().ToLower();
            if (modo == "api")
            {
                cabecalho.Status = "AProcessar";
            }
            else if (modo == "bot")
            {
                cabecalho.Status = "Processar";
            }
            else
            {
                return BadRequest("Modo inválido. Use 'api' ou 'bot'.");
            }

            cabecalho.Data = agora;
            cabecalho.Log_Envio = null;
            await context.SaveChangesAsync();

            return Ok(new
            {
                message = "Reprocessamento solicitado.",
                palmpv = cabecalho.PalMPV,
                status = cabecalho.Status,
                data = cabecalho.Data
            });
        }

        [HttpGet("filter/status")]
        public async Task<IActionResult> GetAllFilterPedisoStatus([FromServices] DataContext context,
         [FromQuery] int pagina,
          [FromQuery] int totalpagina,
          [FromQuery] int codVendedor,
          [FromQuery] int codParceiro,
          [FromQuery] string status
         )
        {
            status = NormalizarStatus(status) ?? status;
            var skip = (pagina - 1) * totalpagina;
            var take = totalpagina;

            List<PortalGrupoAlyne.Model.CabecalhoPedidoVenda> data;
            var total = 0;

            if (status == "todos")
            {
                data =
                await context.CabecalhoPedidoVenda
                .Where(e => e.VendedorId == codVendedor && e.ParceiroId == codParceiro && e.Ativo == "S")
                .OrderByDescending(e => e.Id)
                .Include("Vendedor")
                .Include("TipoNegociacao")
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();

                total = await context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e => e.VendedorId == codVendedor && e.ParceiroId == codParceiro && e.Ativo == "S")
                .CountAsync();

            }
            else
            {
                data =
                await context.CabecalhoPedidoVenda
                .Where(e => e.VendedorId == codVendedor && e.ParceiroId == codParceiro && e.Status.Trim() == status && e.Ativo == "S")
                .OrderByDescending(e => e.Id)
                .Include("Vendedor")
                .Include("TipoNegociacao")
                .AsNoTracking()
                .Skip((pagina - 1) * totalpagina)
                .Take(totalpagina).ToListAsync();
                total = await context.CabecalhoPedidoVenda
                .AsNoTracking()
                .Where(e => e.VendedorId == codVendedor && e.ParceiroId == codParceiro && e.Status.Trim() == status && e.Ativo == "S")
                .CountAsync();

            }
 
            return Ok(new
            {
                total,
                data = data
            });
        }



      




        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            try
            {
                var cabecalho = await _cabecalhoPedidoVendaService.GetPedidoVendaByIdWithItemsAsync(id);
                if (cabecalho == null) return NoContent();

                return Ok(cabecalho);
            }
            catch (Exception ex)
            {
                return BadRequest("Pedido não encontrada.");
            }
        }

        [HttpGet("palmpv/{palMPV}")]
        public async Task<IActionResult> GetByPalMPV(string palMPV)
        {
            try
            {
                var cabecalho = await _cabecalhoPedidoVendaService.GetPedidoVendaByPalMPVWithItemsAsync(palMPV);
                if (cabecalho == null) return NoContent();

                return Ok(cabecalho);
            }
            catch (Exception ex)
            {
                return BadRequest("Pedido não encontrada.");
            }
        }
        //[HttpPost]
        //public async Task<ActionResult<List<CabecalhoPedidoVenda>>> AddPedido(CabecalhoPedidoVenda tabela)
        //{
        //    if (tabela.Valor <= 0)
        //    {
        //        return BadRequest("O Valor do Pedido não pode ser igual a zero.");
        //    }

        //    var existingPedido = await _context.CabecalhoPedidoVenda.FirstOrDefaultAsync(u => u.PalMPV == tabela.PalMPV);

        //    if (existingPedido != null)
        //    {

        //        existingPedido.Data = tabela.Data;
        //        existingPedido.DataEntrega = tabela.DataEntrega;
        //        existingPedido.Filial = tabela.Filial;
        //        existingPedido.Observacao = tabela.Observacao;
        //        existingPedido.PalMPV = tabela.PalMPV;
        //        existingPedido.ParceiroId = tabela.ParceiroId;
        //        existingPedido.pedido = tabela.pedido;
        //        existingPedido.Status = tabela.Status;
        //        existingPedido.TipPed = tabela.TipPed;
        //        existingPedido.TipoNegociacaoId = tabela.TipoNegociacaoId;
        //        existingPedido.Valor = tabela.Valor;
        //        existingPedido.VendedorId = tabela.VendedorId;
        //        existingPedido.Ativo = tabela.Ativo;
        //        existingPedido.Versao = tabela.Versao;


        //        _context.CabecalhoPedidoVenda.Update(existingPedido);
        //        await _context.SaveChangesAsync();

        //        return Ok(new { data = existingPedido, message = "Pedido de Venda existente atualizado com sucesso." });
        //    }

        //    _context.CabecalhoPedidoVenda.Add(tabela);
        //    await _context.SaveChangesAsync();

        //    return Ok(new { data = tabela, message = "Pedido de Venda criado com sucesso." });
        //}

        [HttpGet("listagem")]
        public async Task<ActionResult<IEnumerable<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>>> GetCabecalhoPedidoVenda()
        {
            using (var connection = new MySqlConnection(_configuration.GetConnectionString("DefaultConnection")))
            {
                connection.Open();

                // Sua consulta personalizada
                string selectQuery = "SELECT * FROM CabecalhoPedidoVenda";

                var cabecalhoPedidoVenda = await connection.QueryAsync<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>(selectQuery);

                if (!cabecalhoPedidoVenda.Any())
                {
                    return NotFound(); // Retorna 404 se não houver registros.
                }

                return cabecalhoPedidoVenda.ToList();
            }
        }





        [HttpPost]
        public async Task<ActionResult> AddOrUpdatePedido(PortalGrupoAlyne.Model.CabecalhoPedidoVenda tabela)
        {
            if (tabela.Valor <= 0)
            {
                return BadRequest("O Valor do Pedido não pode ser igual a zero.");
            }

            string MySqlCon = _configuration.GetConnectionString("DefaultConnection");

            using (var connection = new MySqlConnection(MySqlCon))
            {

                try
                {

                    connection.Open();
                    var palMPV = tabela.PalMPV;
                    var selectQuery = "SELECT * FROM CabecalhoPedidoVenda WHERE PalMPV = @PalMPV";
                    MySqlCommand cmd = new MySqlCommand(selectQuery, connection);
                    cmd.Parameters.AddWithValue("@PalMPV", palMPV);

                    //

                    using (MySqlDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            connection.Close();
                            connection.Open();
                            var updateQuery = "UPDATE CabecalhoPedidoVenda SET Data = @Data, DataEntrega = @DataEntrega, Filial = @Filial, Observacao = @Observacao, PalMPV = @PalMPV, ParceiroId = @ParceiroId, pedido = @pedido, Status = @Status, TipPed = @TipPed, TipoNegociacaoId = @TipoNegociacaoId, Valor = @Valor, VendedorId = @VendedorId, Ativo = @Ativo, Versao = @Versao WHERE PalMPV = @PalMPV";
                            cmd = new MySqlCommand(updateQuery, connection);
                            cmd.Parameters.AddWithValue("@Data", tabela.Data);
                            cmd.Parameters.AddWithValue("@DataEntrega", tabela.DataEntrega);
                            cmd.Parameters.AddWithValue("@Filial", tabela.Filial);
                            cmd.Parameters.AddWithValue("@Observacao", tabela.Observacao);
                            cmd.Parameters.AddWithValue("@PalMPV", tabela.PalMPV);
                            cmd.Parameters.AddWithValue("@ParceiroId", tabela.ParceiroId);
                            cmd.Parameters.AddWithValue("@pedido", tabela.pedido);
                            cmd.Parameters.AddWithValue("@Status", tabela.Status);
                            cmd.Parameters.AddWithValue("@TipPed", tabela.TipPed);
                            cmd.Parameters.AddWithValue("@TipoNegociacaoId", tabela.TipoNegociacaoId);
                            cmd.Parameters.AddWithValue("@Valor", tabela.Valor);
                            cmd.Parameters.AddWithValue("@VendedorId", tabela.VendedorId);
                            cmd.Parameters.AddWithValue("@Ativo", tabela.Ativo);
                            cmd.Parameters.AddWithValue("@Versao", tabela.Versao);

                            cmd.ExecuteNonQuery();

                            connection.Close();
                        }
                        else
                        {
                            connection.Close();
                            connection.Open();
                            var insertQuery = "INSERT INTO CabecalhoPedidoVenda (Data, DataEntrega, Filial, Observacao, PalMPV, ParceiroId, pedido, Status, TipPed, TipoNegociacaoId, Valor, VendedorId, Ativo, Versao) VALUES (@Data, @DataEntrega, @Filial, @Observacao, @PalMPV, @ParceiroId, @pedido, @Status, @TipPed, @TipoNegociacaoId, @Valor, @VendedorId, @Ativo, @Versao)";
                            cmd = new MySqlCommand(insertQuery, connection);
                            cmd.Parameters.AddWithValue("@Data", tabela.Data);
                            cmd.Parameters.AddWithValue("@DataEntrega", tabela.DataEntrega);
                            cmd.Parameters.AddWithValue("@Filial", tabela.Filial);
                            cmd.Parameters.AddWithValue("@Observacao", tabela.Observacao);
                            cmd.Parameters.AddWithValue("@PalMPV", tabela.PalMPV);
                            cmd.Parameters.AddWithValue("@ParceiroId", tabela.ParceiroId);
                            cmd.Parameters.AddWithValue("@pedido", tabela.pedido);
                            cmd.Parameters.AddWithValue("@Status", tabela.Status);
                            cmd.Parameters.AddWithValue("@TipPed", tabela.TipPed);
                            cmd.Parameters.AddWithValue("@TipoNegociacaoId", tabela.TipoNegociacaoId);
                            cmd.Parameters.AddWithValue("@Valor", tabela.Valor);
                            cmd.Parameters.AddWithValue("@VendedorId", tabela.VendedorId);
                            cmd.Parameters.AddWithValue("@Ativo", tabela.Ativo);
                            cmd.Parameters.AddWithValue("@Versao", tabela.Versao);

                            cmd.ExecuteNonQuery();
                            connection.Close();
                        }
                    }

                    return Ok("Operação concluída com sucesso.");
                }
                catch (Exception ex)
                {
                    return StatusCode(500, $"Ocorreu um erro durante a conexão. {ex.Message}");
                }
            }
        }



        //[HttpPost("Lista")]
        //public ActionResult AddOrDeletePedidosLista(List<CabecalhoPedidoVenda> listaPedidos)
        //{
        //    try
        //    {
        //        if (listaPedidos == null || listaPedidos.Count == 0)
        //        {
        //            return BadRequest("A lista de pedidos está vazia ou nula.");
        //        }

        //        string MySqlCon = _configuration.GetConnectionString("DefaultConnection");

        //        using (var connection = new MySqlConnection(MySqlCon))
        //        {
        //            connection.Open();
        //            using (var transaction = connection.BeginTransaction())
        //            {
        //                try
        //                {
        //                    foreach (var tabela in listaPedidos)
        //                    {
        //                        if (tabela.Valor <= 0)
        //                        {
        //                            transaction.Rollback();
        //                            return BadRequest("O Valor do Pedido não pode ser igual a zero.");
        //                        }

        //                        var palMPV = tabela.PalMPV;
        //                        var deleteQuery = "DELETE FROM CabecalhoPedidoVenda WHERE PalMPV = @PalMPV";
        //                        MySqlCommand deleteCmd = new MySqlCommand(deleteQuery, connection, transaction);
        //                        deleteCmd.Parameters.AddWithValue("@PalMPV", palMPV);
        //                        deleteCmd.ExecuteNonQuery();

        //                        var insertQuery = "INSERT INTO CabecalhoPedidoVenda (Data, DataEntrega, Filial, Observacao, PalMPV, ParceiroId, pedido, Status, TipPed, TipoNegociacaoId, Valor, VendedorId, Ativo, Versao) VALUES (@Data, @DataEntrega, @Filial, @Observacao, @PalMPV, @ParceiroId, @pedido, @Status, @TipPed, @TipoNegociacaoId, @Valor, @VendedorId, @Ativo, @Versao)";
        //                        MySqlCommand insertCmd = new MySqlCommand(insertQuery, connection, transaction);
        //                        insertCmd.Parameters.AddWithValue("@Data", tabela.Data);
        //                        insertCmd.Parameters.AddWithValue("@DataEntrega", tabela.DataEntrega);
        //                        insertCmd.Parameters.AddWithValue("@Filial", tabela.Filial);
        //                        insertCmd.Parameters.AddWithValue("@Observacao", tabela.Observacao);
        //                        insertCmd.Parameters.AddWithValue("@PalMPV", tabela.PalMPV);
        //                        insertCmd.Parameters.AddWithValue("@ParceiroId", tabela.ParceiroId);
        //                        insertCmd.Parameters.AddWithValue("@pedido", tabela.pedido);
        //                        insertCmd.Parameters.AddWithValue("@Status", tabela.Status);
        //                        insertCmd.Parameters.AddWithValue("@TipPed", tabela.TipPed);
        //                        insertCmd.Parameters.AddWithValue("@TipoNegociacaoId", tabela.TipoNegociacaoId);
        //                        insertCmd.Parameters.AddWithValue("@Valor", tabela.Valor);
        //                        insertCmd.Parameters.AddWithValue("@VendedorId", tabela.VendedorId);
        //                        insertCmd.Parameters.AddWithValue("@Ativo", tabela.Ativo);
        //                        insertCmd.Parameters.AddWithValue("@Versao", tabela.Versao);
        //                        insertCmd.ExecuteNonQuery();
        //                    }

        //                    transaction.Commit();

        //                    return Ok("Operação concluída com sucesso.");
        //                }
        //                catch (Exception ex)
        //                {
        //                    transaction.Rollback();
        //                    return StatusCode(500, $"Ocorreu um erro durante a transação. {ex.Message}");
        //                }
        //            }
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        return StatusCode(500, $"Ocorreu um erro durante a conexão. {ex.Message}");
        //    }
        //}







        //[HttpPost("Lista")]
        //public async Task<ActionResult<List<CabecalhoPedidoVenda>>> AddOrUpdatePedido(List<CabecalhoPedidoVenda> listaTabelas)
        //{

        //    foreach (var tabela in listaTabelas)
        //    {
        //        var existingTabela = await _context.CabecalhoPedidoVenda.FirstOrDefaultAsync(u => u.PalMPV == tabela.PalMPV);

        //        if (existingTabela != null)
        //        {
        //            existingTabela.Data = tabela.Data;
        //            existingTabela.DataEntrega = tabela.DataEntrega;
        //            existingTabela.Filial = tabela.Filial;
        //            existingTabela.Observacao = tabela.Observacao;
        //            existingTabela.PalMPV = tabela.PalMPV;
        //            existingTabela.ParceiroId = tabela.ParceiroId;
        //            existingTabela.pedido = tabela.pedido;
        //            existingTabela.Status = tabela.Status;
        //            existingTabela.TipPed = tabela.TipPed;
        //            existingTabela.TipoNegociacaoId = tabela.TipoNegociacaoId;
        //            existingTabela.Valor = tabela.Valor;
        //            existingTabela.VendedorId = tabela.VendedorId;
        //            existingTabela.Ativo = tabela.Ativo;
        //            existingTabela.Versao = tabela.Versao;


        //            _context.CabecalhoPedidoVenda.Update(existingTabela);
        //        }
        //        else
        //        {
        //            _context.CabecalhoPedidoVenda.Add(tabela);
        //        }
        //    }

        //    await _context.SaveChangesAsync();

        //    return Ok(new { data = listaTabelas, message = "Pedidos de Venda criados/atualizados com sucesso." });
        //}






        [HttpPut("{id}")]

        public IActionResult Update(int id, CabecalhoPedidoVendaDto model)
        {
            _cabecalhoPedidoVendaService.Update(id, model);

            return Ok(new { message = "Pedido atualizado com sucesso" });
        }


        [HttpPut("{id}/status")]
        public IActionResult UpdateStatus(int id)
        {
            var pedido = _context.CabecalhoPedidoVenda.Find(id);
            if (pedido == null)
            {
                return NotFound();
            }

            pedido.Status = "Falhou";
            _context.SaveChanges();

            return Ok(new { message = "Erro de comunicação com o Sankya, Envio Pendente" });
        }

        [HttpPut("statusErroPalMPV")]
        public IActionResult StatusErroPalMPV([FromQuery] string PalMPV)
        {
            var pedido = _context.CabecalhoPedidoVenda.FirstOrDefault(p => p.PalMPV == PalMPV);

            if (pedido == null)
            {
                return NotFound(new { message = "Pedido não encontrado" });
            }

            pedido.Status = "Pendente";
            _context.SaveChanges();

            return Ok(new { message = "Status atualizado para Pendente" });
        }


        [HttpPut("{id}/statusErro")]
        public IActionResult UpdateStatusErro(int id)
        {
            var pedido = _context.CabecalhoPedidoVenda.Find(id);
            if (pedido == null)
            {
                return NotFound();
            }

            pedido.Status = "Pendente";
            _context.SaveChanges();

            return Ok(new { message = "Erro ao Enviar Pedido" });
        }

        [HttpPut("palmpv")]
        public async Task<ActionResult> UpdateInativar(List<string> palmpvList)
        {
            if (palmpvList == null || palmpvList.Count == 0)
            {
                return BadRequest("A lista de PalMPV está vazia.");
            }

            var pedidos = await _context.CabecalhoPedidoVenda
                .Where(p => palmpvList.Contains(p.PalMPV))
                .ToListAsync();

            if (pedidos == null || pedidos.Count == 0)
            {
                return BadRequest("Pedidos não encontrados.");
            }

            foreach (var pedido in pedidos)
            {
                pedido.Ativo = "N";
            }

            await _context.SaveChangesAsync();

            return Ok("Pedidos Inativados");
        }


        [HttpPut("palmpv/{palmpv}")]
        public async Task<ActionResult<List<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>>> UpdatePropertyInList(string palmpv)
        {
            var pedidos = await _context.CabecalhoPedidoVenda
                .Where(p => p.PalMPV == palmpv)
                .ToListAsync();

            if (pedidos == null || pedidos.Count == 0)
            {
                return BadRequest("Pedidos não encontrados.");
            }

            foreach (var pedido in pedidos)
            {
                pedido.Ativo = "N"; 
            }

            await _context.SaveChangesAsync();

            return Ok("Propriedade Ativo atualizada com sucesso em todos os pedidos com PalMPV igual a '" + palmpv + "'.");
        }





        [HttpDelete("{id}")]
        public async Task<ActionResult<List<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>>> Delete(int id)
        {
            var pedido = await _context.CabecalhoPedidoVenda.FindAsync(id);
            if (pedido == null)
                return BadRequest("Pedido não encontrada");

            _context.CabecalhoPedidoVenda.Remove(pedido);
            await _context.SaveChangesAsync();

            return Ok("Pedido de Venda excluído com sucesso!");
        }

        [HttpDelete("palmpv/{palmpv}")]
        public async Task<ActionResult<List<PortalGrupoAlyne.Model.CabecalhoPedidoVenda>>> DeleteByPalMPV(string palmpv)
        {
            var pedido = await _context.CabecalhoPedidoVenda.FirstOrDefaultAsync(p => p.PalMPV == palmpv);
            if (pedido == null)
                return BadRequest("Pedido não encontrado");

            _context.CabecalhoPedidoVenda.Remove(pedido);
            await _context.SaveChangesAsync();

            return Ok("Pedido de Venda excluído com sucesso!");
        }

    }
}
