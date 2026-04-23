using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using PortalGrupoAlyne.Services;
using System.Diagnostics;

namespace PortalGrupoAlyne.Controllers
{
   //[Authorize]
    [Route("api/Sankhya")]
    [ApiController]
    public class SankhyaReceberDadosController : ControllerBase
    {
        private readonly IConfiguration _configuration;

        public SankhyaReceberDadosController(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        [HttpPost("ReceberDados")]
        [AllowAnonymous]
        public async Task<ActionResult<string>> Processar([FromQuery] string tabela, [FromQuery] int vendedorId)
        {
            var sw = Stopwatch.StartNew();
            var response = await SankhyaReceberDadosService.processar(_configuration, tabela, vendedorId);
            sw.Stop();

            try
            {
                var responseStr = response?.ToString() ?? "";
                var sucesso = responseStr.StartsWith("Sucesso", StringComparison.OrdinalIgnoreCase);
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                await using var con = new MySqlConnection(connectionString);
                await con.OpenAsync();

                var existe = await con.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1)
                      FROM information_schema.tables
                      WHERE table_schema = DATABASE()
                        AND table_name = 'SankhyaRecebimentoLog';");
                if (existe > 0)
                {
                    var now = DateTime.Now;
                    var criadoEm = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
                    await con.ExecuteAsync(
                        @"INSERT INTO SankhyaRecebimentoLog
                          (CriadoEm, VendedorId, Tabela, Sucesso, Resposta, DuracaoMs)
                          VALUES (@CriadoEm, @VendedorId, @Tabela, @Sucesso, @Resposta, @DuracaoMs);",
                        new
                        {
                            CriadoEm = criadoEm,
                            VendedorId = vendedorId,
                            Tabela = tabela,
                            Sucesso = sucesso ? 1 : 0,
                            Resposta = responseStr.Length > 1000 ? responseStr.Substring(0, 1000) : responseStr,
                            DuracaoMs = (int)sw.ElapsedMilliseconds
                        });
                }
            }
            catch
            {
            }

            return Ok(response);
        }

        [HttpPost("ReceberDadosLote")]
        [AllowAnonymous]
        public async Task<ActionResult<object>> ProcessarLote([FromQuery] int vendedorId, [FromQuery] string? tabelas)
        {
            var lista = (tabelas ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .ToArray();

            if (lista.Length == 0)
            {
                lista = new[]
                {
                    "Vendedor",
                    "TipoNegociacao",
                    "Parceiro",
                    "GrupoProduto",
                    "Produto",
                    "TabelaPreco",
                    "TabelaPrecoAdicional",
                    "ItemTabela",
                    "TabelaPrecoParceiro",
                    "Titulo"
                };
            }

            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            await using var con = new MySqlConnection(connectionString);
            await con.OpenAsync();

            var podeLogar = false;
            try
            {
                var existe = await con.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1)
                      FROM information_schema.tables
                      WHERE table_schema = DATABASE()
                        AND table_name = 'SankhyaRecebimentoLog';");
                podeLogar = existe > 0;
            }
            catch
            {
                podeLogar = false;
            }

            var totalSw = Stopwatch.StartNew();
            var resultados = new List<object>();

            await SankhyaService.ExecuteWithLoginLogout(_configuration, SankhyaService.SankhyaAuthScope.RD, async () =>
            {
                foreach (var tabela in lista)
                {
                    var sw = Stopwatch.StartNew();
                    var resp = await SankhyaReceberDadosService.processarSemLogin(_configuration, tabela, vendedorId);
                    sw.Stop();

                    var respStr = resp?.ToString() ?? "";
                    var sucesso = respStr.StartsWith("Sucesso", StringComparison.OrdinalIgnoreCase);
                    resultados.Add(new
                    {
                        tabela,
                        sucesso,
                        resposta = respStr,
                        duracaoMs = (int)sw.ElapsedMilliseconds
                    });

                    if (podeLogar)
                    {
                        try
                        {
                            var now = DateTime.Now;
                            var criadoEm = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
                            await con.ExecuteAsync(
                                @"INSERT INTO SankhyaRecebimentoLog
                                  (CriadoEm, VendedorId, Tabela, Sucesso, Resposta, DuracaoMs)
                                  VALUES (@CriadoEm, @VendedorId, @Tabela, @Sucesso, @Resposta, @DuracaoMs);",
                                new
                                {
                                    CriadoEm = criadoEm,
                                    VendedorId = vendedorId,
                                    Tabela = tabela,
                                    Sucesso = sucesso ? 1 : 0,
                                    Resposta = respStr.Length > 1000 ? respStr.Substring(0, 1000) : respStr,
                                    DuracaoMs = (int)sw.ElapsedMilliseconds
                                });
                        }
                        catch
                        {
                        }
                    }
                }
            });

            totalSw.Stop();

            return Ok(new
            {
                vendedorId,
                totalMs = (int)totalSw.ElapsedMilliseconds,
                resultados
            });
        }

        [HttpGet("RecebimentoLog/ultimo")]
        [AllowAnonymous]
        public async Task<ActionResult<object>> ObterUltimoRecebimentoLog([FromQuery] int vendedorId)
        {
            try
            {
                var connectionString = _configuration.GetConnectionString("DefaultConnection");
                await using var con = new MySqlConnection(connectionString);
                await con.OpenAsync();

                var existe = await con.ExecuteScalarAsync<int>(
                    @"SELECT COUNT(1)
                      FROM information_schema.tables
                      WHERE table_schema = DATABASE()
                        AND table_name = 'SankhyaRecebimentoLog';");
                if (existe <= 0)
                {
                    return Ok(new
                    {
                        ultimoSucessoEm = (DateTime?)null,
                        ultimoRegistroEm = (DateTime?)null,
                        tabelasComErro = Array.Empty<string>()
                    });
                }

                var data = await con.QueryFirstOrDefaultAsync(
                    @"SELECT
                        (SELECT MAX(CriadoEm)
                         FROM SankhyaRecebimentoLog
                         WHERE VendedorId = @VendedorId AND Sucesso = 1) AS UltimoSucessoEm,
                        (SELECT MAX(CriadoEm)
                         FROM SankhyaRecebimentoLog
                         WHERE VendedorId = @VendedorId) AS UltimoRegistroEm;",
                    new { VendedorId = vendedorId });

                DateTime? ultimoRegistroEm = (DateTime?)data?.UltimoRegistroEm;
                IEnumerable<string> falhas = Array.Empty<string>();
                if (ultimoRegistroEm.HasValue)
                {
                    falhas = await con.QueryAsync<string>(
                        @"SELECT Tabela
                          FROM SankhyaRecebimentoLog
                          WHERE VendedorId = @VendedorId
                            AND CriadoEm = @CriadoEm
                            AND Sucesso = 0;",
                        new { VendedorId = vendedorId, CriadoEm = ultimoRegistroEm.Value });
                }

                var tabelasComErro = falhas
                    .Where(t => !string.IsNullOrWhiteSpace(t))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(t => t)
                    .ToArray();

                return Ok(new
                {
                    ultimoSucessoEm = (DateTime?)data?.UltimoSucessoEm,
                    ultimoRegistroEm,
                    tabelasComErro
                });
            }
            catch
            {
                return Ok(new
                {
                    ultimoSucessoEm = (DateTime?)null,
                    ultimoRegistroEm = (DateTime?)null,
                    tabelasComErro = Array.Empty<string>()
                });
            }
        }

        /// <summary>
        /// Recebimento isolado para tela de Orçamento: atualiza Produto (opcional) e itens da tabela de preço selecionada, sem vínculo com vendedor/parceiro.
        /// </summary>
        [HttpPost("ReceberDadosOrcamento")]
        [AllowAnonymous]
        public async Task<ActionResult<object>> ReceberDadosOrcamento(
            [FromQuery] int tabelaPrecoId,
            [FromQuery] bool includeProduto = true)
        {
            var sw = Stopwatch.StartNew();
            var response = await SankhyaReceberDadosService.processarOrcamentoTabelaPreco(
                _configuration,
                tabelaPrecoId,
                includeProduto);
            sw.Stop();
            return Ok(new
            {
                tabelaPrecoId,
                includeProduto,
                resultado = response,
                ms = (int)sw.ElapsedMilliseconds
            });
        }

    }
}
