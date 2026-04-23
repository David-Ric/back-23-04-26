using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortalGrupoAlyne.Data;

namespace PortalGrupoAlyne.Controllers
{
    [Route("api/ia/tools")]
    [ApiController]
    public class IAToolsController : ControllerBase
    {
        private readonly DataContext _context;

        public IAToolsController(DataContext context)
        {
            _context = context;
        }

        [HttpGet("ranking-representantes")]
        public async Task<IActionResult> RankingRepresentantes(
            [FromQuery] DateTime dataIni,
            [FromQuery] DateTime dataFim,
            [FromQuery] int? coordenadorId,
            [FromQuery] string? uf,
            [FromQuery] int top = 10
        )
        {
            if (top <= 0) top = 10;
            if (top > 100) top = 100;

            var q = _context.IaFatoVendasDia.AsNoTracking()
                .Where(v => v.DataVenda >= dataIni.Date && v.DataVenda <= dataFim.Date);

            if (coordenadorId.HasValue && coordenadorId.Value > 0)
            {
                q = q.Where(v => v.CoordenadorId == coordenadorId.Value);
            }

            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                q = q.Where(v => (v.UF ?? "").ToUpper() == ufNorm);
            }

            var grouped = await q
                .GroupBy(v => new { v.VendedorId, v.CoordenadorId })
                .Select(g => new
                {
                    vendedorId = g.Key.VendedorId,
                    coordenadorId = g.Key.CoordenadorId,
                    valor = g.Sum(x => x.Valor),
                    quantidade = g.Sum(x => x.Quantidade),
                    pedidos = g.Sum(x => x.Pedidos)
                })
                .OrderByDescending(x => x.valor)
                .Take(top)
                .ToListAsync();

            var vendedorIds = grouped.Select(x => x.vendedorId).Distinct().ToList();
            var coordIds = grouped.Where(x => x.coordenadorId.HasValue).Select(x => x.coordenadorId!.Value).Distinct().ToList();

            var vendedores = await _context.IaDimVendedor.AsNoTracking()
                .Where(v => vendedorIds.Contains(v.VendedorId))
                .Select(v => new { v.VendedorId, v.Nome })
                .ToListAsync();

            var coords = await _context.IaDimCoordenador.AsNoTracking()
                .Where(c => coordIds.Contains(c.CoordenadorId))
                .Select(c => new { c.CoordenadorId, c.Nome })
                .ToListAsync();

            var vendedorById = vendedores.ToDictionary(x => x.VendedorId, x => x.Nome);
            var coordById = coords.ToDictionary(x => x.CoordenadorId, x => x.Nome);

            var result = grouped.Select(x => new
            {
                x.vendedorId,
                vendedorNome = vendedorById.TryGetValue(x.vendedorId, out var vn) ? vn : "",
                x.coordenadorId,
                coordenadorNome = x.coordenadorId.HasValue && coordById.TryGetValue(x.coordenadorId.Value, out var cn) ? cn : "",
                x.valor,
                x.quantidade,
                x.pedidos
            });

            return Ok(new { dataIni = dataIni.Date, dataFim = dataFim.Date, top, data = result });
        }

        [HttpGet("top-produtos")]
        public async Task<IActionResult> TopProdutos(
            [FromQuery] DateTime dataIni,
            [FromQuery] DateTime dataFim,
            [FromQuery] string? uf,
            [FromQuery] int? parceiroId,
            [FromQuery] int top = 10,
            [FromQuery] string ordem = "mais"
        )
        {
            if (top <= 0) top = 10;
            if (top > 100) top = 100;

            var q = _context.IaFatoVendasDia.AsNoTracking()
                .Where(v => v.DataVenda >= dataIni.Date && v.DataVenda <= dataFim.Date);

            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                q = q.Where(v => (v.UF ?? "").ToUpper() == ufNorm);
            }

            if (parceiroId.HasValue && parceiroId.Value > 0)
            {
                q = q.Where(v => v.ParceiroId == parceiroId.Value);
            }

            var grouped = q
                .GroupBy(v => v.ProdutoId)
                .Select(g => new
                {
                    produtoId = g.Key,
                    valor = g.Sum(x => x.Valor),
                    quantidade = g.Sum(x => x.Quantidade),
                    pedidos = g.Sum(x => x.Pedidos)
                });

            var isMenos = string.Equals((ordem ?? "").Trim(), "menos", StringComparison.OrdinalIgnoreCase);
            grouped = isMenos ? grouped.OrderBy(x => x.valor) : grouped.OrderByDescending(x => x.valor);

            var data = await grouped.Take(top).ToListAsync();
            var produtoIds = data.Select(x => x.produtoId).Distinct().ToList();

            var produtos = await _context.IaDimProduto.AsNoTracking()
                .Where(p => produtoIds.Contains(p.ProdutoId))
                .Select(p => new { p.ProdutoId, p.Descricao })
                .ToListAsync();
            var prodById = produtos.ToDictionary(x => x.ProdutoId, x => x.Descricao);

            var result = data.Select(x => new
            {
                x.produtoId,
                produtoDescricao = prodById.TryGetValue(x.produtoId, out var d) ? d : "",
                x.valor,
                x.quantidade,
                x.pedidos
            });

            return Ok(new { dataIni = dataIni.Date, dataFim = dataFim.Date, top, ordem = isMenos ? "menos" : "mais", data = result });
        }

        [HttpGet("top-clientes")]
        public async Task<IActionResult> TopClientes(
            [FromQuery] DateTime dataIni,
            [FromQuery] DateTime dataFim,
            [FromQuery] string? uf,
            [FromQuery] int top = 10,
            [FromQuery] string ordem = "mais"
        )
        {
            if (top <= 0) top = 10;
            if (top > 100) top = 100;

            var q = _context.IaFatoVendasDia.AsNoTracking()
                .Where(v => v.DataVenda >= dataIni.Date && v.DataVenda <= dataFim.Date);

            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                q = q.Where(v => (v.UF ?? "").ToUpper() == ufNorm);
            }

            var grouped = q
                .GroupBy(v => v.ParceiroId)
                .Select(g => new
                {
                    parceiroId = g.Key,
                    valor = g.Sum(x => x.Valor),
                    quantidade = g.Sum(x => x.Quantidade),
                    pedidos = g.Sum(x => x.Pedidos)
                });

            var isMenos = string.Equals((ordem ?? "").Trim(), "menos", StringComparison.OrdinalIgnoreCase);
            grouped = isMenos ? grouped.OrderBy(x => x.valor) : grouped.OrderByDescending(x => x.valor);

            var data = await grouped.Take(top).ToListAsync();
            var parceiroIds = data.Select(x => x.parceiroId).Distinct().ToList();

            var parceiros = await _context.IaDimParceiro.AsNoTracking()
                .Where(p => parceiroIds.Contains(p.ParceiroId))
                .Select(p => new { p.ParceiroId, p.Nome, p.UF })
                .ToListAsync();
            var parceiroById = parceiros.ToDictionary(x => x.ParceiroId, x => x);

            var result = data.Select(x => new
            {
                x.parceiroId,
                parceiroNome = parceiroById.TryGetValue(x.parceiroId, out var p) ? p.Nome : "",
                uf = parceiroById.TryGetValue(x.parceiroId, out var p2) ? p2.UF : null,
                x.valor,
                x.quantidade,
                x.pedidos
            });

            return Ok(new { dataIni = dataIni.Date, dataFim = dataFim.Date, top, ordem = isMenos ? "menos" : "mais", data = result });
        }

        [HttpGet("mix-cliente")]
        public async Task<IActionResult> MixCliente(
            [FromQuery] int parceiroId,
            [FromQuery] DateTime dataIni,
            [FromQuery] DateTime dataFim,
            [FromQuery] int top = 20
        )
        {
            if (parceiroId <= 0) return BadRequest(new { message = "parceiroId inválido" });
            if (top <= 0) top = 20;
            if (top > 200) top = 200;

            var data = await _context.IaFatoVendasDia.AsNoTracking()
                .Where(v => v.ParceiroId == parceiroId && v.DataVenda >= dataIni.Date && v.DataVenda <= dataFim.Date)
                .GroupBy(v => v.ProdutoId)
                .Select(g => new
                {
                    produtoId = g.Key,
                    valor = g.Sum(x => x.Valor),
                    quantidade = g.Sum(x => x.Quantidade),
                    pedidos = g.Sum(x => x.Pedidos)
                })
                .OrderByDescending(x => x.valor)
                .Take(top)
                .ToListAsync();

            var produtoIds = data.Select(x => x.produtoId).Distinct().ToList();
            var produtos = await _context.IaDimProduto.AsNoTracking()
                .Where(p => produtoIds.Contains(p.ProdutoId))
                .Select(p => new { p.ProdutoId, p.Descricao, p.Grupo, p.Marca })
                .ToListAsync();
            var prodById = produtos.ToDictionary(x => x.ProdutoId, x => x);

            var result = data.Select(x => new
            {
                x.produtoId,
                produtoDescricao = prodById.TryGetValue(x.produtoId, out var p) ? p.Descricao : "",
                grupo = prodById.TryGetValue(x.produtoId, out var p2) ? p2.Grupo : null,
                marca = prodById.TryGetValue(x.produtoId, out var p3) ? p3.Marca : null,
                x.valor,
                x.quantidade,
                x.pedidos
            });

            return Ok(new { parceiroId, dataIni = dataIni.Date, dataFim = dataFim.Date, top, data = result });
        }

        [HttpGet("vendas-vs-meta")]
        public async Task<IActionResult> VendasVsMeta(
            [FromQuery] string anoMes,
            [FromQuery] string nivel = "GERAL",
            [FromQuery] int? coordenadorId = null,
            [FromQuery] int? vendedorId = null,
            [FromQuery] string? uf = null
        )
        {
            var am = (anoMes ?? "").Trim();
            if (am.Length != 7) return BadRequest(new { message = "anoMes inválido (use YYYY-MM)" });

            var n = (nivel ?? "GERAL").Trim().ToUpperInvariant();
            var iniMes = DateTime.Parse($"{am}-01").Date;
            var fimMes = iniMes.AddMonths(1).AddDays(-1);

            var q = _context.IaFatoVendasDia.AsNoTracking()
                .Where(v => v.DataVenda >= iniMes && v.DataVenda <= fimMes);

            if (coordenadorId.HasValue && coordenadorId.Value > 0) q = q.Where(v => v.CoordenadorId == coordenadorId.Value);
            if (vendedorId.HasValue && vendedorId.Value > 0) q = q.Where(v => v.VendedorId == vendedorId.Value);
            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                q = q.Where(v => (v.UF ?? "").ToUpper() == ufNorm);
            }

            var vendas = await q.SumAsync(v => (decimal?)v.Valor) ?? 0m;

            var metaQ = _context.IaFatoMetasMes.AsNoTracking()
                .Where(m => m.AnoMes == am && m.Nivel == n);

            if (coordenadorId.HasValue && coordenadorId.Value > 0) metaQ = metaQ.Where(m => m.CoordenadorId == coordenadorId.Value);
            else metaQ = metaQ.Where(m => m.CoordenadorId == null);

            if (vendedorId.HasValue && vendedorId.Value > 0) metaQ = metaQ.Where(m => m.VendedorId == vendedorId.Value);
            else metaQ = metaQ.Where(m => m.VendedorId == null);

            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                metaQ = metaQ.Where(m => (m.UF ?? "").ToUpper() == ufNorm);
            }
            else
            {
                metaQ = metaQ.Where(m => m.UF == null);
            }

            var meta = await metaQ.SumAsync(m => (decimal?)m.MetaValor) ?? 0m;

            return Ok(new { anoMes = am, nivel = n, vendas, meta, diferenca = vendas - meta });
        }

        [HttpGet("vendas-yoy-mes")]
        public async Task<IActionResult> VendasYoYMes(
            [FromQuery] string anoMes,
            [FromQuery] int? coordenadorId = null,
            [FromQuery] int? vendedorId = null,
            [FromQuery] string? uf = null
        )
        {
            var am = (anoMes ?? "").Trim();
            if (am.Length != 7) return BadRequest(new { message = "anoMes inválido (use YYYY-MM)" });
            var anoMesAnterior = $"{int.Parse(am.Substring(0, 4)) - 1:D4}-{am.Substring(5, 2)}";

            var q = _context.IaFatoVendasDia.AsNoTracking();

            if (coordenadorId.HasValue && coordenadorId.Value > 0) q = q.Where(v => v.CoordenadorId == coordenadorId.Value);
            if (vendedorId.HasValue && vendedorId.Value > 0) q = q.Where(v => v.VendedorId == vendedorId.Value);
            if (!string.IsNullOrWhiteSpace(uf))
            {
                var ufNorm = uf.Trim().ToUpperInvariant();
                q = q.Where(v => (v.UF ?? "").ToUpper() == ufNorm);
            }

            var iniMes = DateTime.Parse($"{am}-01").Date;
            var fimMes = iniMes.AddMonths(1).AddDays(-1);
            var iniMesAnt = DateTime.Parse($"{anoMesAnterior}-01").Date;
            var fimMesAnt = iniMesAnt.AddMonths(1).AddDays(-1);

            var vendas = await q
                .Where(v => v.DataVenda >= iniMes && v.DataVenda <= fimMes)
                .SumAsync(v => (decimal?)v.Valor) ?? 0m;

            var vendasAnterior = await q
                .Where(v => v.DataVenda >= iniMesAnt && v.DataVenda <= fimMesAnt)
                .SumAsync(v => (decimal?)v.Valor) ?? 0m;

            var variacao = vendasAnterior == 0 ? (decimal?)null : (vendas - vendasAnterior) / vendasAnterior;

            return Ok(new { anoMes = am, anoMesAnterior, vendas, vendasAnterior, variacao });
        }
    }
}
