using System.Globalization;

namespace PortalGrupoAlyne.Persist
{
    public class GestaoDocumentosRepository : IGestaoDocumentosRepository
    {
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _configuration;

        public GestaoDocumentosRepository(IWebHostEnvironment env, IConfiguration configuration)
        {
            _env = env;
            _configuration = configuration;
        }

        public async Task<string> SaveAsync(IFormFile file, int usuarioId, DateTime dataArquivado, CancellationToken cancellationToken = default)
        {
            var relativeFolder = Path.Combine(
                usuarioId.ToString(CultureInfo.InvariantCulture),
                dataArquivado.ToString("yyyy"),
                dataArquivado.ToString("MM")
            );

            var ext = Path.GetExtension(file.FileName ?? string.Empty).ToLowerInvariant();
            var fileName = $"{Guid.NewGuid():N}{ext}";
            var relativePath = Path.Combine(relativeFolder, fileName);
            var absolutePath = ResolveAbsolutePath(relativePath);
            var directory = Path.GetDirectoryName(absolutePath) ?? string.Empty;

            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = new FileStream(absolutePath, FileMode.Create, FileAccess.Write, FileShare.None);
            await file.CopyToAsync(stream, cancellationToken);
            return relativePath.Replace("\\", "/");
        }

        public async Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default)
        {
            var absolutePath = ResolveAbsolutePath(relativePath);
            if (!File.Exists(absolutePath))
            {
                return null;
            }

            var ms = new MemoryStream();
            await using var fs = new FileStream(absolutePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            await fs.CopyToAsync(ms, cancellationToken);
            ms.Position = 0;
            return ms;
        }

        public Task<bool> DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
        {
            var absolutePath = ResolveAbsolutePath(relativePath);
            if (!File.Exists(absolutePath))
            {
                return Task.FromResult(false);
            }

            File.Delete(absolutePath);
            return Task.FromResult(true);
        }

        public string ResolveAbsolutePath(string relativePath)
        {
            var configuredRoot = (_configuration["DocumentosStorage:RootPath"] ?? string.Empty).Trim();
            var root = string.IsNullOrWhiteSpace(configuredRoot)
                ? Path.Combine(_env.ContentRootPath, "RelatoriosAlyne")
                : configuredRoot;

            return Path.Combine(root, relativePath.Replace("/", Path.DirectorySeparatorChar.ToString()));
        }
    }
}
