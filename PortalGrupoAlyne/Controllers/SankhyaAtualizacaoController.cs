using Dapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using PortalGrupoAlyne.Data;
using PortalGrupoAlyne.Extension;
using PortalGrupoAlyne.Model.Dtos.Sankhya;
using PortalGrupoAlyne.Services;
using System.Diagnostics;
using System.Security.Claims;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PortalGrupoAlyne.Controllers
{
    [Authorize]
    [Route("api/SankhyaAtualizacao")]
    [ApiController]
    public class SankhyaAtualizacaoController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly DataContext _context;

        public SankhyaAtualizacaoController(IConfiguration configuration, DataContext context)
        {
            _configuration = configuration;
            _context = context;
        }

        public sealed class AtualizacaoRequest
        {
            [JsonPropertyName("tabelas")]
            public List<string>? Tabelas { get; set; }

            [JsonPropertyName("vendedorIds")]
            public List<int>? VendedorIds { get; set; }
        }

        private sealed class ResultadoItem
        {
            public int VendedorId { get; set; }
            public string Tabela { get; set; } = string.Empty;
            public bool Sucesso { get; set; }
            public string Resposta { get; set; } = string.Empty;
            public int DuracaoMs { get; set; }
        }

        private sealed class HistoricoObsPayload
        {
            public int UsuarioId { get; set; }
            public string UsuarioUsername { get; set; } = string.Empty;
            public bool TodosVendedores { get; set; }
            public List<int> VendedorIds { get; set; } = new();
            public List<string> Tabelas { get; set; } = new();
            public int TotalExecucoes { get; set; }
            public int Sucesso { get; set; }
            public int Falha { get; set; }
            public List<string> Erros { get; set; } = new();
        }

        private sealed class SankhyaRecebimentoLogRow
        {
            public DateTime CriadoEm { get; set; }
            public DateTime BucketEm { get; set; }
            public int VendedorId { get; set; }
            public string Tabela { get; set; } = string.Empty;
            public int Sucesso { get; set; }
            public string? Resposta { get; set; }
            public int? DuracaoMs { get; set; }
        }

        public sealed class ConverterVigenciaRequest
        {
            [JsonPropertyName("vendedorId")]
            public int VendedorId { get; set; }

            [JsonPropertyName("parceiroIds")]
            public List<int>? ParceiroIds { get; set; }
        }

        private static List<int> ParseParceiroIds(string? parceiroIdsCsv, List<int>? parceiroIdsBody = null)
        {
            var ids = new List<int>();
            if (parceiroIdsBody != null)
            {
                ids.AddRange(parceiroIdsBody);
            }

            if (!string.IsNullOrWhiteSpace(parceiroIdsCsv))
            {
                var split = parceiroIdsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var part in split)
                {
                    if (int.TryParse(part, out var id))
                    {
                        ids.Add(id);
                    }
                }
            }

            return ids
                .Where(id => id > 0)
                .Distinct()
                .ToList();
        }

        private static List<Dictionary<string, object?>> QueryRowsToDictionary(QueryResponse? query)
        {
            var result = new List<Dictionary<string, object?>>();
            if (query == null || query.status != "1" || query.responseBody.fieldsMetadata == null || query.responseBody.rows == null)
            {
                return result;
            }

            var fields = query.responseBody.fieldsMetadata.ToList();
            foreach (var row in query.responseBody.rows)
            {
                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < fields.Count; i++)
                {
                    var field = fields[i];
                    object? value = i < row.Count ? row[i] : null;
                    dict[field.name] = value;
                }
                result.Add(dict);
            }

            return result;
        }

        private static string BuildSqlTabelasPrecoGrid(int vendedorId, List<int> parceiroIds)
        {
            var parceirosCsv = string.Join(",", parceiroIds);
            return $@"
WITH VIGENCIAS AS (
    SELECT
        PAR.CODPARC AS PARCEIRO_ID,
        PAR.NOMEPARC AS PARCEIRO_NOME,
        PAEM.CODEMP,
        PAEM.CODTAB,
        NTA.NOMETAB,
        TAB.NUTAB,
        TAB.DTVIGOR AS VIGENCIA_TABELA,
        DENSE_RANK() OVER (
            PARTITION BY PAR.CODPARC, PAEM.CODEMP, PAEM.CODTAB
            ORDER BY TAB.DTVIGOR DESC, TAB.NUTAB DESC
        ) AS RN_VIGENCIA
    FROM TGFPAEM PAEM
    JOIN TGFPAR PAR ON PAR.CODPARC = PAEM.CODPARC
    JOIN TGFNTA NTA ON NTA.CODTAB = PAEM.CODTAB
    JOIN TGFTAB TAB ON TAB.CODTAB = PAEM.CODTAB
    WHERE PAR.CODVEND = {vendedorId}
      AND PAR.CODPARC IN ({parceirosCsv})
      AND PAEM.CODEMP IN (1,2,3)
      AND ISNULL(NTA.ATIVO, 'N') = 'S'
      AND CONVERT(DATE, TAB.DTVIGOR) <= CONVERT(DATE, GETDATE())
),
VIGENCIAS_FILTRADAS AS (
    SELECT
        PARCEIRO_ID,
        PARCEIRO_NOME,
        CODEMP,
        CODTAB,
        NOMETAB,
        NUTAB,
        VIGENCIA_TABELA,
        RN_VIGENCIA
    FROM VIGENCIAS
    WHERE RN_VIGENCIA <= 2
),
ITENS AS (
    SELECT
        VF.PARCEIRO_ID,
        VF.PARCEIRO_NOME,
        VF.CODEMP,
        VF.CODTAB,
        VF.NOMETAB,
        VF.NUTAB,
        VF.VIGENCIA_TABELA,
        VF.RN_VIGENCIA,
        EXC.CODPROD,
        PRO.DESCRPROD,
        CONVERT(INT, SUBSTRING(RTRIM(PRO.CODGRUPOPROD), 2, 5)) AS GRUPO_ID,
        GRU.DESCRGRUPOPROD AS GRUPO_NOME,
        EXC.VLRVENDA,
        ISNULL(PRO.ATIVO, 'N') AS PRODUTO_ATIVO,
        ISNULL(NTA.ATIVO, 'N') AS TABELA_ATIVA
    FROM VIGENCIAS_FILTRADAS VF
    JOIN TGFNTA NTA ON NTA.CODTAB = VF.CODTAB
    JOIN TGFEXC EXC ON EXC.NUTAB = VF.NUTAB
    JOIN TGFPRO PRO ON PRO.CODPROD = EXC.CODPROD
    LEFT JOIN TGFGRU GRU ON GRU.CODGRUPOPROD = PRO.CODGRUPOPROD
    WHERE ISNULL(PRO.ATIVO, 'N') = 'S'
      AND CAST(EXC.CODPROD AS VARCHAR(30)) LIKE CAST(VF.CODEMP AS VARCHAR(3)) + '%'
)
SELECT
    PARCEIRO_ID,
    PARCEIRO_NOME,
    CODEMP,
    CODTAB,
    NOMETAB,
    NUTAB,
    VIGENCIA_TABELA,
    CASE WHEN RN_VIGENCIA = 1 THEN 'S' ELSE 'N' END AS VIGENCIA_ATUAL,
    CODPROD,
    DESCRPROD,
    GRUPO_ID,
    GRUPO_NOME,
    VLRVENDA,
    PRODUTO_ATIVO,
    TABELA_ATIVA
FROM ITENS
ORDER BY
    PARCEIRO_ID,
    CODEMP,
    CODTAB,
    VIGENCIA_TABELA DESC,
    CODPROD";
        }

        private static string BuildSqlVigenciasParaConverter(int vendedorId, List<int> parceiroIds)
        {
            var parceirosCsv = string.Join(",", parceiroIds);
            return $@"
WITH TABELAS_ALVO AS (
    SELECT DISTINCT
        PAR.CODPARC AS PARCEIRO_ID,
        PAEM.CODEMP,
        TAB.CODTAB
    FROM TGFPAEM PAEM
    JOIN TGFPAR PAR ON PAR.CODPARC = PAEM.CODPARC
    JOIN TGFNTA NTA ON NTA.CODTAB = PAEM.CODTAB
    JOIN TGFTAB TAB ON TAB.CODTAB = NTA.CODTAB
    WHERE PAR.CODVEND = {vendedorId}
      AND PAR.CODPARC IN ({parceirosCsv})
      AND PAEM.CODEMP IN (1,2,3)
      AND ISNULL(NTA.ATIVO, 'N') = 'S'
      AND CONVERT(DATE, TAB.DTVIGOR) <= CONVERT(DATE, GETDATE())
),
RANKED AS (
    SELECT
        TAB.CODTAB,
        TAB.NUTAB,
        TAB.DTVIGOR,
        ROW_NUMBER() OVER (
            PARTITION BY TAB.CODTAB
            ORDER BY TAB.DTVIGOR DESC, TAB.NUTAB DESC
        ) AS RN
    FROM TGFTAB TAB
    JOIN TABELAS_ALVO ALVO ON ALVO.CODTAB = TAB.CODTAB
    WHERE CONVERT(DATE, TAB.DTVIGOR) <= CONVERT(DATE, GETDATE())
),
ALVO_UPDATE AS (
    SELECT
        ANT.NUTAB AS NUTAB_ANTIGO,
        ANT.DTVIGOR AS VIGENCIA_ANTIGA,
        NOV.DTVIGOR AS VIGENCIA_NOVA
    FROM RANKED NOV
    JOIN RANKED ANT ON ANT.CODTAB = NOV.CODTAB
    WHERE NOV.RN = 1
      AND ANT.RN = 2
      AND ANT.DTVIGOR < NOV.DTVIGOR
)
SELECT
    NUTAB_ANTIGO,
    VIGENCIA_ANTIGA,
    VIGENCIA_NOVA
FROM ALVO_UPDATE
ORDER BY NUTAB_ANTIGO;";
        }

        private static DateTime? ParseSankhyaDate(object? raw)
        {
            var s = Convert.ToString(raw)?.Trim();
            if (string.IsNullOrWhiteSpace(s)) return null;

            var formats = new[]
            {
                "ddMMyyyy HH:mm:ss",
                "dd/MM/yyyy HH:mm:ss",
                "dd/MM/yyyy",
                "yyyy-MM-dd HH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss",
                "yyyy-MM-ddTHH:mm:ss.fff",
                "yyyy-MM-dd"
            };

            if (DateTime.TryParseExact(s, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedExact))
                return parsedExact;
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed;

            return null;
        }

        [HttpGet("tabelas-preco")]
        public async Task<IActionResult> TabelasPreco([FromQuery] int vendedorId, [FromQuery] string? parceiroIds)
        {
            if (vendedorId <= 0)
            {
                return BadRequest("Informe o vendedor.");
            }

            var ids = ParseParceiroIds(parceiroIds);
            if (ids.Count == 0)
            {
                return BadRequest("Informe ao menos um parceiro.");
            }

            var sql = BuildSqlTabelasPrecoGrid(vendedorId, ids);
            QueryResponse? query;
            try
            {
                query = await SankhyaService.ExecuteWithLoginLogout(
                    _configuration,
                    SankhyaService.SankhyaAuthScope.RD,
                    () => SankhyaService.executeQuery(_configuration, sql, SankhyaService.SankhyaAuthScope.RD));
            }
            catch (Exception ex)
            {
                return BadRequest("Erro ao consultar Sankhya: " + ex.Message);
            }

            if (query == null || query.status != "1")
            {
                return BadRequest("Erro ao consultar Sankhya: " + (query?.statusMessage ?? "sem detalhes"));
            }

            var data = QueryRowsToDictionary(query);
            return Ok(new
            {
                vendedorId,
                parceiroIds = ids,
                total = data.Count,
                data
            });
        }

        [HttpPost("tabelas-preco/converter-vigencia")]
        public async Task<IActionResult> ConverterVigencia([FromBody] ConverterVigenciaRequest request)
        {
            if (request == null || request.VendedorId <= 0)
            {
                return BadRequest("Informe o vendedor.");
            }

            var ids = ParseParceiroIds(null, request.ParceiroIds);
            if (ids.Count == 0)
            {
                return BadRequest("Informe ao menos um parceiro.");
            }

            var sqlUpdateCandidates = BuildSqlVigenciasParaConverter(request.VendedorId, ids);
            QueryResponse? updateCandidatesResult;
            try
            {
                updateCandidatesResult = await SankhyaService.ExecuteWithLoginLogout(
                    _configuration,
                    SankhyaService.SankhyaAuthScope.RD,
                    () => SankhyaService.executeQuery(_configuration, sqlUpdateCandidates, SankhyaService.SankhyaAuthScope.RD));
            }
            catch (Exception ex)
            {
                return BadRequest("Erro ao converter vigências: " + ex.Message);
            }

            if (updateCandidatesResult == null || updateCandidatesResult.status != "1")
            {
                return BadRequest("Erro ao converter vigências: " + (updateCandidatesResult?.statusMessage ?? "sem detalhes"));
            }

            var linhasAtualizadas = 0;
            var falhasConversao = new List<object>();
            var updateRows = QueryRowsToDictionary(updateCandidatesResult);
            foreach (var row in updateRows)
            {
                var nutabRaw = row.TryGetValue("NUTAB_ANTIGO", out var nVal) ? nVal : null;
                var vigenciaNovaRaw = row.TryGetValue("VIGENCIA_NOVA", out var vVal) ? vVal : null;
                if (!int.TryParse(Convert.ToString(nutabRaw), out var nutab) || nutab <= 0)
                {
                    falhasConversao.Add(new { nutab = Convert.ToString(nutabRaw), motivo = "NUTAB inválido" });
                    continue;
                }

                var vigenciaNova = ParseSankhyaDate(vigenciaNovaRaw);
                if (!vigenciaNova.HasValue)
                {
                    falhasConversao.Add(new { nutab, motivo = "VIGENCIA_NOVA inválida", valor = Convert.ToString(vigenciaNovaRaw) });
                    continue;
                }

                try
                {
                    var ok = await SankhyaService.ExecuteWithLoginLogout(
                        _configuration,
                        SankhyaService.SankhyaAuthScope.RD,
                        () => SankhyaService.AtualizarTgfTabVigencia(_configuration, nutab, vigenciaNova.Value, DateTime.Now, SankhyaService.SankhyaAuthScope.RD));
                    if (ok) linhasAtualizadas++;
                    else falhasConversao.Add(new { nutab, motivo = "Sankhya recusou a atualização via saveRecord" });
                }
                catch (Exception ex)
                {
                    falhasConversao.Add(new { nutab, motivo = ex.Message });
                }
            }

            var sqlGrid = BuildSqlTabelasPrecoGrid(request.VendedorId, ids);
            QueryResponse? query;
            try
            {
                query = await SankhyaService.ExecuteWithLoginLogout(
                    _configuration,
                    SankhyaService.SankhyaAuthScope.RD,
                    () => SankhyaService.executeQuery(_configuration, sqlGrid, SankhyaService.SankhyaAuthScope.RD));
            }
            catch (Exception ex)
            {
                return BadRequest("Vigências convertidas, mas falha ao recarregar grid: " + ex.Message);
            }

            var data = QueryRowsToDictionary(query);
            return Ok(new
            {
                vendedorId = request.VendedorId,
                parceiroIds = ids,
                linhasAtualizadas,
                falhasConversao,
                total = data.Count,
                data
            });
        }

        [HttpGet("historico")]
        public async Task<IActionResult> Historico(
            [FromQuery] int pagina = 1,
            [FromQuery] int totalpagina = 10,
            [FromQuery] int vendedorId = 0,
            [FromQuery] DateTime? inicio = null,
            [FromQuery] DateTime? fim = null,
            CancellationToken cancellationToken = default)
        {
            if (pagina <= 0) pagina = 1;
            if (totalpagina <= 0) totalpagina = 10;
            if (totalpagina > 100) totalpagina = 100;

            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            await using var con = new MySqlConnection(connectionString);
            await con.OpenAsync(cancellationToken);

            var existe = await con.ExecuteScalarAsync<int>(
                @"SELECT COUNT(1)
                  FROM information_schema.tables
                  WHERE table_schema = DATABASE()
                    AND table_name = 'SankhyaRecebimentoLog';");
            if (existe <= 0)
            {
                return Ok(new { total = 0, data = Array.Empty<object>() });
            }

            var whereBase = new List<string>();
            var args = new DynamicParameters();
            if (inicio.HasValue)
            {
                whereBase.Add("CriadoEm >= @Inicio");
                args.Add("Inicio", inicio.Value);
            }
            if (fim.HasValue)
            {
                whereBase.Add("CriadoEm <= @Fim");
                args.Add("Fim", fim.Value);
            }

            var whereBuckets = new List<string>(whereBase);
            if (vendedorId > 0)
            {
                whereBuckets.Add("VendedorId = @VendedorId");
                args.Add("VendedorId", vendedorId);
            }

            var whereBaseSql = whereBase.Count == 0 ? "" : ("WHERE " + string.Join(" AND ", whereBase));
            var whereBucketsSql = whereBuckets.Count == 0 ? "" : ("WHERE " + string.Join(" AND ", whereBuckets));
            var bucketExpr = "TIMESTAMP(DATE(CriadoEm), MAKETIME(HOUR(CriadoEm), MINUTE(CriadoEm), 0))";

            var total = await con.ExecuteScalarAsync<int>(
                $@"SELECT COUNT(1)
                   FROM (
                     SELECT DISTINCT {bucketExpr} AS BucketEm
                     FROM SankhyaRecebimentoLog
                     {whereBucketsSql}
                   ) t;",
                args);

            args.Add("Skip", (pagina - 1) * totalpagina);
            args.Add("Take", totalpagina);

            var buckets = (await con.QueryAsync<DateTime>(
                $@"SELECT DISTINCT {bucketExpr} AS BucketEm
                   FROM SankhyaRecebimentoLog
                   {whereBucketsSql}
                   ORDER BY BucketEm DESC
                   LIMIT @Take OFFSET @Skip;",
                args)).ToList();

            if (buckets.Count == 0)
            {
                return Ok(new { total = 0, data = Array.Empty<object>() });
            }

            var rows = (await con.QueryAsync<SankhyaRecebimentoLogRow>(
                $@"SELECT
                    CriadoEm,
                    {bucketExpr} AS BucketEm,
                    VendedorId,
                    Tabela,
                    Sucesso,
                    Resposta,
                    DuracaoMs
                  FROM SankhyaRecebimentoLog
                  {whereBaseSql}
                  {(whereBase.Count == 0 ? "WHERE" : "AND")} {bucketExpr} IN @Buckets
                  ORDER BY BucketEm DESC, VendedorId, Tabela;",
                new { Buckets = buckets, Inicio = inicio, Fim = fim }))
                .ToList();

            var data = buckets
                .OrderByDescending(d => d)
                .Select(criadoEm =>
                {
                    var g = rows.Where(r => r.BucketEm == criadoEm).ToList();
                    var vendedorIdsGroup = g.Select(r => r.VendedorId).Distinct().OrderBy(id => id).ToArray();
                    var tabelasGroup = g.Select(r => r.Tabela).Where(t => !string.IsNullOrWhiteSpace(t)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t).ToArray();
                    var sucessoCount = g.Count(r => r.Sucesso == 1);
                    var falhaCount = g.Count(r => r.Sucesso != 1);
                    var erros = g
                        .Where(r => r.Sucesso != 1)
                        .Select(r => $"{r.Tabela} (Vendedor {r.VendedorId}): {r.Resposta ?? ""}".Trim())
                        .Where(s => !string.IsNullOrWhiteSpace(s) && s != ":")
                        .Distinct()
                        .Take(200)
                        .ToArray();

                    return new
                    {
                        id = criadoEm.ToString("yyyyMMddHHmmssfff"),
                        createdAtIso = DateTime.SpecifyKind(criadoEm, DateTimeKind.Local).ToUniversalTime().ToString("o"),
                        usuarioId = 0,
                        usuarioUsername = "",
                        vendedorIds = vendedorIdsGroup,
                        tabelas = tabelasGroup,
                        totalExecucoes = g.Count,
                        sucesso = sucessoCount,
                        falha = falhaCount,
                        erros
                    };
                })
                .ToList();

            return Ok(new { total, data });
        }

        [HttpPost("executar")]
        public async Task<IActionResult> Executar([FromBody] AtualizacaoRequest request, CancellationToken cancellationToken)
        {
            if (User?.Identity?.IsAuthenticated != true)
            {
                return Unauthorized();
            }

            var tabelas = (request?.Tabelas ?? new List<string>())
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (tabelas.Count == 0)
            {
                return BadRequest("Informe ao menos uma tabela para atualizar.");
            }

            var permitidas = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Vendedor",
                "TipoNegociacao",
                "Parceiro",
                "GrupoProduto",
                "Produto",
                "TabelaPreco",
                "ItemTabela",
                "TabelaPrecoParceiro",
                "Titulo"
            };

            var invalidas = tabelas.Where(t => !permitidas.Contains(t)).ToList();
            if (invalidas.Count > 0)
            {
                return BadRequest("Tabelas inválidas: " + string.Join(", ", invalidas));
            }

            var vendedorIds = (request?.VendedorIds ?? new List<int>())
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            var todosVendedores = vendedorIds.Count == 0;

            if (vendedorIds.Count == 0)
            {
                vendedorIds = await _context.Vendedor
                    .AsNoTracking()
                    .Where(v => v.Status == "S")
                    .Select(v => v.Id)
                    .OrderBy(id => id)
                    .ToListAsync(cancellationToken);
            }

            if (vendedorIds.Count == 0)
            {
                return Ok(new
                {
                    tabelas,
                    vendedorIds = Array.Empty<int>(),
                    totalExecucoes = 0,
                    sucesso = 0,
                    falha = 0,
                    resultados = Array.Empty<object>()
                });
            }

            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            await using var con = new MySqlConnection(connectionString);
            await con.OpenAsync(cancellationToken);

            var lockOk = await con.ExecuteScalarAsync<int>("SELECT GET_LOCK('SANKHYA_ATUALIZACAO_MANUAL', 0);");
            if (lockOk != 1)
            {
                return StatusCode(409, "Já existe uma atualização em andamento. Tente novamente em instantes.");
            }

            try
            {
                var resultados = new List<ResultadoItem>();
                var sucesso = 0;
                var falha = 0;
                var podeLogarRecebimento = false;
                var criadoEmLote = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, DateTime.Now.Hour, DateTime.Now.Minute, 0);
                var logsRecebimento = new List<object>();

                try
                {
                    var existe = await con.ExecuteScalarAsync<int>(
                        @"SELECT COUNT(1)
                          FROM information_schema.tables
                          WHERE table_schema = DATABASE()
                            AND table_name = 'SankhyaRecebimentoLog';");
                    podeLogarRecebimento = existe > 0;
                }
                catch
                {
                    podeLogarRecebimento = false;
                }

                if (podeLogarRecebimento)
                {
                    try
                    {
                        await con.ExecuteAsync(
                            @"DELETE FROM SankhyaRecebimentoLog
                              WHERE CriadoEm < DATE_SUB(NOW(), INTERVAL 2 DAY);");
                    }
                    catch
                    {
                    }
                }

                foreach (var vendedorId in vendedorIds)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    foreach (var tabela in tabelas)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var sw = Stopwatch.StartNew();
                        var response = await SankhyaReceberDadosService.processar(_configuration, tabela, vendedorId);
                        sw.Stop();

                        var responseStr = response?.ToString() ?? "";
                        var ok = string.Equals(responseStr, "Sucesso", StringComparison.OrdinalIgnoreCase);
                        if (ok) sucesso++;
                        else falha++;

                        if (podeLogarRecebimento)
                        {
                            var respTrunc = responseStr.Length > 1000 ? responseStr.Substring(0, 1000) : responseStr;
                            logsRecebimento.Add(new
                            {
                                CriadoEm = criadoEmLote,
                                VendedorId = vendedorId,
                                Tabela = tabela,
                                Sucesso = ok ? 1 : 0,
                                Resposta = respTrunc,
                                DuracaoMs = (int)sw.ElapsedMilliseconds
                            });
                        }

                        resultados.Add(new ResultadoItem
                        {
                            VendedorId = vendedorId,
                            Tabela = tabela,
                            Sucesso = ok,
                            Resposta = responseStr,
                            DuracaoMs = (int)sw.ElapsedMilliseconds
                        });
                    }
                }

                if (podeLogarRecebimento && logsRecebimento.Count > 0)
                {
                    try
                    {
                        await con.ExecuteAsync(
                            @"INSERT INTO SankhyaRecebimentoLog
                              (CriadoEm, VendedorId, Tabela, Sucesso, Resposta, DuracaoMs)
                              VALUES (@CriadoEm, @VendedorId, @Tabela, @Sucesso, @Resposta, @DuracaoMs);",
                            logsRecebimento);
                    }
                    catch
                    {
                    }
                }

                var errosResposta = resultados
                    .Where(r => !r.Sucesso)
                    .Select(r => $"{r.Tabela} (Vendedor {r.VendedorId}): {r.Resposta}")
                    .Where(s => !string.IsNullOrWhiteSpace(s))
                    .Distinct()
                    .Take(200)
                    .ToList();

                try
                {
                    var username = User?.FindFirstValue(ClaimTypes.Name) ?? "";
                    var userIdStr = User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0";
                    _ = int.TryParse(userIdStr, out var usuarioId);

                    var payload = new HistoricoObsPayload
                    {
                        UsuarioId = usuarioId,
                        UsuarioUsername = username,
                        TodosVendedores = todosVendedores,
                        VendedorIds = todosVendedores ? new List<int>() : (request?.VendedorIds ?? new List<int>()).Where(id => id > 0).Distinct().ToList(),
                        Tabelas = tabelas,
                        TotalExecucoes = resultados.Count,
                        Sucesso = sucesso,
                        Falha = falha,
                        Erros = errosResposta
                    };

                    var log = new LogAcao
                    {
                        UserName = string.IsNullOrWhiteSpace(username) ? "desconhecido" : username,
                        Tabela = "SankhyaAtualizacao",
                        Metodo = "EXECUTAR",
                        Codigo = null,
                        Obs = JsonSerializer.Serialize(payload),
                        Data = DateTime.Now
                    };

                    _context.LogAcao.Add(log);
                    await _context.SaveChangesAsync(cancellationToken);
                }
                catch
                {
                }

                return Ok(new
                {
                    tabelas,
                    vendedorIds = todosVendedores ? Array.Empty<int>() : vendedorIds.ToArray(),
                    totalExecucoes = resultados.Count,
                    sucesso,
                    falha,
                    erros = errosResposta,
                    resultados = resultados.Select(r => new
                    {
                        vendedorId = r.VendedorId,
                        tabela = r.Tabela,
                        sucesso = r.Sucesso,
                        resposta = r.Resposta,
                        duracaoMs = r.DuracaoMs
                    })
                });
            }
            finally
            {
                await con.ExecuteScalarAsync<int>("SELECT RELEASE_LOCK('SANKHYA_ATUALIZACAO_MANUAL');");
            }
        }

        // Mantido para compatibilidade futura; atualmente qualquer usuário autenticado pode executar
        private Task<bool> PodeExecutarAsync(CancellationToken cancellationToken) =>
            Task.FromResult(User?.Identity?.IsAuthenticated == true);
    }
}
