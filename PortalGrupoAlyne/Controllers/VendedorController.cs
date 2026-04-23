using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PortalGrupoAlyne.Extension;
using PortalGrupoAlyne.Model;
using PortalGrupoAlyne.Model.Dtos;
using PortalGrupoAlyne.Services;
using System.Text.RegularExpressions;


namespace PortalGrupoAlyne.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class VendedorController : ControllerBase
    {
        private readonly DataContext _context;
        private IMapper _mapper;
        private IVendedorService _vendedorService;

        public VendedorController(IMapper mapper, IVendedorService vendedorService, DataContext context)
        {
            _vendedorService = vendedorService;
            _context = context;
            _mapper = mapper;
        }

        public class TransferirCarteiraRequest
        {
            public int VendedorOrigemId { get; set; }
            public int VendedorDestinoId { get; set; }
        }

        public class TransferirCarteiraEtapaDto
        {
            public string Etapa { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public string Detalhe { get; set; } = string.Empty;
        }

        public class TransferirCarteiraResponse
        {
            public int VendedorOrigemId { get; set; }
            public string VendedorOrigemNome { get; set; } = string.Empty;
            public int VendedorDestinoId { get; set; }
            public string VendedorDestinoNome { get; set; } = string.Empty;
            public int ParceirosAtualizados { get; set; }
            public int PedidosAtualizados { get; set; }
            public int ItensAtualizados { get; set; }
            public List<TransferirCarteiraEtapaDto> Etapas { get; set; } = new();
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromServices] DataContext context,
            [FromQuery] int pagina,
             [FromQuery] int totalpagina
            )
        {
            var total = await context.Vendedor.CountAsync();
            var data = await context.Vendedor.AsNoTracking().Skip((pagina - 1) * totalpagina).Take(totalpagina).ToListAsync();

            return Ok(new
            {
                total,
                data = data
            });
        }

        [HttpGet("filter")]
        public async Task<IActionResult> GetAllFilter([FromServices] DataContext context,
            [FromQuery] int pagina,
             [FromQuery] int totalpagina,
            [FromQuery] string filter

            )
        {

            var skip = (pagina - 1) * totalpagina;
            var take = totalpagina;

            var vendedores = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Nome.ToLower().Contains(filter.ToLower())))
                .OrderBy(e => e.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            var total = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Nome.ToLower().Contains(filter.ToLower())))
                .CountAsync();

            return Ok(new
            {
                total,
                data = vendedores
            });
        }
       
        [HttpGet("filter/status")]
        public async Task<IActionResult> GetAllFilterStatus([FromServices] DataContext context,
        [FromQuery] int pagina,
        [FromQuery] int totalpagina,
        [FromQuery] string filter)
        {
            var skip = (pagina - 1) * totalpagina;
            var take = totalpagina;

            var vendedores = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Status.ToLower().Contains(filter.ToLower())))
                .OrderBy(e => e.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            var total = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Status.ToLower().Contains(filter.ToLower())))
                .CountAsync();

            return Ok(new
            {
                total,
                data = vendedores
            });
        }

        [HttpGet("filter/codigo")]
        public async Task<IActionResult> GetAllFilterCodigo([FromServices] DataContext context,
           [FromQuery] int pagina,
            [FromQuery] int totalpagina,
           [FromQuery] int codigo

           )
        {

            var skip = (pagina - 1) * totalpagina;
            var take = totalpagina;

            var vendedores = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Id== codigo))
                .OrderBy(e => e.Id)
                .Skip(skip)
                .Take(take)
                .ToListAsync();

            var total = await context.Vendedor
                .AsNoTracking()
                .Where(e => (e.Id == codigo))
                .CountAsync();

            return Ok(new
            {
                total,
                data = vendedores
            });
        }

        [HttpGet("promotor")]
        public async Task<IActionResult> GetAllPromotor([FromServices] DataContext context,
          [FromQuery] int pagina,
           [FromQuery] int totalpagina,
          [FromQuery] string filter

          )
        {
            
            var vendedores = await context.Vendedor.AsNoTracking().Skip((pagina - 1) * totalpagina).Take(totalpagina)
                                       .Where(e => (e.Tipo.ToLower().Contains(filter.ToLower())))
                         .OrderBy(e => e.Id).ToListAsync();
            var total = vendedores.Count();

            return Ok(new
            {
                total,
                data = vendedores
            });
        }

        //[HttpGet("{id}")]
        //public async Task<ActionResult<Vendedor>> Get(int id)
        //{
        //    var vendedor = await _context.Vendedor.FindAsync(id);
        //    if (vendedor == null)
        //        return BadRequest("Vendedor não encontrado.");
        //    return Ok(vendedor);
        //}

        [HttpGet("{id}")]
        public async Task<IActionResult> GetById(int id)
        {
            try
            {
                var vendedor = await _vendedorService.GetVendedorByIdAsync(id);
                if (vendedor == null) return NoContent();

                return Ok(vendedor);
            }
            catch (Exception ex)
            {
                return BadRequest("Vendedor não encontrado.");
            }
        }

        [HttpPost("transferir-carteira")]
        public async Task<IActionResult> TransferirCarteira([FromBody] TransferirCarteiraRequest request)
        {
            var etapas = new List<TransferirCarteiraEtapaDto>();

            if (request == null)
            {
                return BadRequest("Payload inválido.");
            }

            if (request.VendedorOrigemId <= 0 || request.VendedorDestinoId <= 0)
            {
                return BadRequest("Selecione o vendedor de origem e o vendedor de destino.");
            }

            if (request.VendedorOrigemId == request.VendedorDestinoId)
            {
                return BadRequest("O vendedor de origem deve ser diferente do vendedor de destino.");
            }

            var vendedorOrigem = await _context.Vendedor
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == request.VendedorOrigemId);

            if (vendedorOrigem == null)
            {
                return BadRequest("Vendedor de origem não encontrado.");
            }

            var vendedorDestino = await _context.Vendedor
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == request.VendedorDestinoId);

            if (vendedorDestino == null)
            {
                return BadRequest("Vendedor de destino não encontrado.");
            }

            etapas.Add(new TransferirCarteiraEtapaDto
            {
                Etapa = "Validação",
                Status = "concluido",
                Detalhe = $"Origem: {vendedorOrigem.Nome} ({vendedorOrigem.Id}) | Destino: {vendedorDestino.Nome} ({vendedorDestino.Id})"
            });

            TransferirCarteiraResponse? resultado = null;

            try
            {
                var strategy = _context.Database.CreateExecutionStrategy();
                await strategy.ExecuteAsync(async () =>
                {
                    await using var transaction = await _context.Database.BeginTransactionAsync();

                    try
                    {
                        var parceiros = await _context.Parceiro
                            .Where(p => p.VendedorId == request.VendedorOrigemId)
                            .ToListAsync();

                        var parceiroIds = parceiros.Select(p => p.id).ToList();
                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Leitura da carteira",
                            Status = "concluido",
                            Detalhe = $"{parceiros.Count} parceiro(s) encontrado(s) na carteira do vendedor de origem."
                        });

                        foreach (var parceiro in parceiros)
                        {
                            parceiro.VendedorId = request.VendedorDestinoId;
                        }

                        var pedidos = parceiroIds.Count == 0
                            ? new List<CabecalhoPedidoVenda>()
                            : await _context.CabecalhoPedidoVenda
                                .Where(c => parceiroIds.Contains(c.ParceiroId))
                                .ToListAsync();

                        foreach (var pedido in pedidos)
                        {
                            pedido.VendedorId = request.VendedorDestinoId;
                        }

                        var palmpvs = pedidos
                            .Where(p => !string.IsNullOrWhiteSpace(p.PalMPV))
                            .Select(p => p.PalMPV!)
                            .Distinct()
                            .ToList();

                        var itens = palmpvs.Count == 0
                            ? new List<ItemPedidoVenda>()
                            : await _context.ItemPedidoVenda
                                .Where(i => i.PalMPV != null && palmpvs.Contains(i.PalMPV))
                                .ToListAsync();

                        foreach (var item in itens)
                        {
                            item.VendedorId = request.VendedorDestinoId;
                        }

                        await _context.SaveChangesAsync();
                        await transaction.CommitAsync();

                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Migração de parceiros",
                            Status = "concluido",
                            Detalhe = $"{parceiros.Count} parceiro(s) transferido(s) para {vendedorDestino.Nome}."
                        });
                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Migração de pedidos",
                            Status = "concluido",
                            Detalhe = $"{pedidos.Count} pedido(s) vinculado(s) aos parceiros transferidos foram atualizados."
                        });
                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Migração de itens",
                            Status = "concluido",
                            Detalhe = $"{itens.Count} item(ns) de pedido foram atualizados."
                        });
                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Conclusão",
                            Status = "concluido",
                            Detalhe = "Transferência de carteira finalizada com sucesso."
                        });

                        resultado = new TransferirCarteiraResponse
                        {
                            VendedorOrigemId = vendedorOrigem.Id,
                            VendedorOrigemNome = vendedorOrigem.Nome ?? string.Empty,
                            VendedorDestinoId = vendedorDestino.Id,
                            VendedorDestinoNome = vendedorDestino.Nome ?? string.Empty,
                            ParceirosAtualizados = parceiros.Count,
                            PedidosAtualizados = pedidos.Count,
                            ItensAtualizados = itens.Count,
                            Etapas = etapas
                        };
                    }
                    catch (Exception ex)
                    {
                        await transaction.RollbackAsync();
                        etapas.Add(new TransferirCarteiraEtapaDto
                        {
                            Etapa = "Erro",
                            Status = "falha",
                            Detalhe = ex.Message
                        });
                        throw;
                    }
                });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "Erro ao transferir carteira.",
                    detalhe = ex.Message,
                    etapas
                });
            }

            return Ok(resultado);
        }




        [HttpPost]
        public async Task<ActionResult<List<Vendedor>>> AddVendedor(Vendedor vendedor)
        {
            if (_context.Vendedor.Any(u => u.Id == vendedor.Id))
            {
                return BadRequest("Vendedor ja existe na base de dados.");
            }
            if (_context.Vendedor.Any(u => u.Nome == vendedor.Nome))
            {
                return BadRequest("Vendedor ja existe na base de dados.");
            }
            _context.Vendedor.Add(vendedor);
            await _context.SaveChangesAsync();

            return Ok((new { message = "Vendedor criado com sucesso" }));
        }



        [HttpPut("{id}")]
        public IActionResult Update(int id, VendedorDto model)
        {
            _vendedorService.Update(id, model);
            return Ok(new { message = "Vendedor atualizado com sucesso" });
        }


        [HttpDelete("{id}")]
        public async Task<ActionResult<List<Vendedor>>> Delete(int id)
        {
            var vendedor = await _context.Vendedor.FindAsync(id);
            if (vendedor == null)
                return BadRequest("Vendedor não encontrado");

            _context.Vendedor.Remove(vendedor);
            await _context.SaveChangesAsync();

            return Ok("Vendedor deletado com sucesso!");
        }
    }
}
