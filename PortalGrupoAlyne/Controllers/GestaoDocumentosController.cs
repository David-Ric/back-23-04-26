using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PortalGrupoAlyne.Persist;
using System.IO.Compression;
using System.Security.Claims;

namespace PortalGrupoAlyne.Controllers
{
    [Authorize]
    [ApiController]
    [Route("api/gestao-documentos")]
    public class GestaoDocumentosController : ControllerBase
    {
        private static readonly string[] AllowedExtensions = new[] { ".pdf", ".doc", ".docx", ".xls", ".xlsx" };

        /// <summary>Fortaleza/CE — usado ao gravar <see cref="GestaoDocumento.DataArquivado"/> e no nome do ZIP de backup.</summary>
        private static TimeZoneInfo FortalezaTz()
        {
            var id = OperatingSystem.IsWindows()
                ? "E. South America Standard Time"
                : "America/Fortaleza";
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }

        /// <summary>Momento do arquivamento no horário civil de Fortaleza (persistido em <see cref="GestaoDocumento.DataArquivado"/>).</summary>
        private static DateTime ObterMomentoArquivadoFortaleza()
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, FortalezaTz());
        }

        private static DateTime AgoraFortalezaParaNomeArquivo()
        {
            return ObterMomentoArquivadoFortaleza();
        }

        private readonly DataContext _context;
        private readonly IGestaoDocumentosRepository _repository;

        public GestaoDocumentosController(DataContext context, IGestaoDocumentosRepository repository)
        {
            _context = context;
            _repository = repository;
        }

        [HttpGet]
        public async Task<IActionResult> Listar([FromQuery] string? nomeArquivo, [FromQuery] DateTime? inicio, [FromQuery] DateTime? fim)
        {
            var (usuarioId, grupoUsuarioId) = GetUsuarioLogado();
            if (usuarioId <= 0)
            {
                return Unauthorized();
            }

            var query = _context.GestaoDocumento
                .AsNoTracking()
                .Where(x => x.UsuarioId == usuarioId && x.GrupoUsuarioId == grupoUsuarioId);

            if (!string.IsNullOrWhiteSpace(nomeArquivo))
            {
                var normalized = nomeArquivo.Trim().ToLower();
                query = query.Where(x => x.NomeArquivo.ToLower().Contains(normalized));
            }

            if (inicio.HasValue)
            {
                var dt = inicio.Value.Date;
                query = query.Where(x => x.DataArquivado >= dt);
            }

            if (fim.HasValue)
            {
                var dt = fim.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(x => x.DataArquivado <= dt);
            }

            var data = await query
                .OrderByDescending(x => x.DataArquivado)
                .Select(x => new
                {
                    x.Id,
                    x.DataArquivado,
                    x.NomeArquivo,
                    x.ContentType
                })
                .ToListAsync();

            return Ok(data);
        }

        [HttpPost]
        [RequestSizeLimit(100_000_000)]
        public async Task<IActionResult> Salvar([FromForm] List<IFormFile> arquivos)
        {
            var (usuarioId, grupoUsuarioId) = GetUsuarioLogado();
            if (usuarioId <= 0)
            {
                return Unauthorized();
            }

            if (arquivos == null || arquivos.Count == 0)
            {
                return BadRequest("Selecione ao menos um arquivo.");
            }

            var agora = ObterMomentoArquivadoFortaleza();
            var itens = new List<GestaoDocumento>();

            foreach (var file in arquivos)
            {
                if (file == null || file.Length == 0)
                {
                    continue;
                }

                var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
                if (!AllowedExtensions.Contains(ext))
                {
                    return BadRequest($"Extensão não permitida: {ext}");
                }

                var relativePath = await _repository.SaveAsync(file, usuarioId, agora);

                itens.Add(new GestaoDocumento
                {
                    UsuarioId = usuarioId,
                    GrupoUsuarioId = grupoUsuarioId,
                    Url = relativePath,
                    NomeArquivo = file.FileName ?? "arquivo",
                    ContentType = file.ContentType ?? "application/octet-stream",
                    TamanhoBytes = file.Length,
                    DataArquivado = agora
                });
            }

            if (itens.Count == 0)
            {
                return BadRequest("Nenhum arquivo válido foi enviado.");
            }

            _context.GestaoDocumento.AddRange(itens);
            await _context.SaveChangesAsync();
            return Ok(new { total = itens.Count });
        }

        [HttpGet("{id:int}/arquivo")]
        public async Task<IActionResult> ObterArquivo(int id, [FromQuery] bool download = false)
        {
            var (usuarioId, grupoUsuarioId) = GetUsuarioLogado();
            var item = await _context.GestaoDocumento.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.UsuarioId == usuarioId && x.GrupoUsuarioId == grupoUsuarioId);

            if (item == null)
            {
                return NotFound();
            }

            var stream = await _repository.OpenReadAsync(item.Url);
            if (stream == null)
            {
                return NotFound("Arquivo não encontrado no servidor.");
            }

            Response.Headers["Content-Disposition"] = $"{(download ? "attachment" : "inline")}; filename=\"{item.NomeArquivo.Replace("\"", "")}\"";
            return File(stream, item.ContentType, item.NomeArquivo, enableRangeProcessing: true);
        }

        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Excluir(int id)
        {
            var (usuarioId, grupoUsuarioId) = GetUsuarioLogado();
            var item = await _context.GestaoDocumento
                .FirstOrDefaultAsync(x => x.Id == id && x.UsuarioId == usuarioId && x.GrupoUsuarioId == grupoUsuarioId);

            if (item == null)
            {
                return NotFound();
            }

            await _repository.DeleteAsync(item.Url);
            _context.GestaoDocumento.Remove(item);
            await _context.SaveChangesAsync();
            return Ok();
        }

        [HttpGet("backup")]
        public async Task<IActionResult> Backup([FromQuery] DateTime inicio, [FromQuery] DateTime fim)
        {
            var (usuarioId, grupoUsuarioId) = GetUsuarioLogado();
            if (fim < inicio)
            {
                return BadRequest("Período inválido.");
            }

            var fimInclusive = fim.Date.AddDays(1).AddTicks(-1);
            var itens = await _context.GestaoDocumento
                .AsNoTracking()
                .Where(x => x.UsuarioId == usuarioId
                    && x.GrupoUsuarioId == grupoUsuarioId
                    && x.DataArquivado >= inicio.Date
                    && x.DataArquivado <= fimInclusive)
                .OrderBy(x => x.DataArquivado)
                .ToListAsync();

            if (itens.Count == 0)
            {
                return BadRequest("Nenhum documento encontrado para o período selecionado.");
            }

            await using var zipMs = new MemoryStream();
            using (var archive = new ZipArchive(zipMs, ZipArchiveMode.Create, true))
            {
                foreach (var item in itens)
                {
                    var stream = await _repository.OpenReadAsync(item.Url);
                    if (stream == null)
                    {
                        continue;
                    }

                    var entryName = $"{item.DataArquivado:yyyyMMdd_HHmmss}_{item.NomeArquivo}";
                    var entry = archive.CreateEntry(entryName, CompressionLevel.Fastest);
                    await using var entryStream = entry.Open();
                    await stream.CopyToAsync(entryStream);
                }
            }

            zipMs.Position = 0;
            return File(zipMs.ToArray(), "application/zip", $"backup-documentos-{AgoraFortalezaParaNomeArquivo():yyyyMMddHHmmss}.zip");
        }

        private (int usuarioId, int grupoUsuarioId) GetUsuarioLogado()
        {
            var usuarioIdRaw = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0";
            var grupoRaw = User.FindFirst("GrupoId")?.Value ?? "0";

            _ = int.TryParse(usuarioIdRaw, out var usuarioId);
            _ = int.TryParse(grupoRaw, out var grupoUsuarioId);
            return (usuarioId, grupoUsuarioId);
        }
    }
}
