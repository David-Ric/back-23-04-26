namespace PortalGrupoAlyne.Persist
{
    public interface IGestaoDocumentosRepository
    {
        Task<string> SaveAsync(IFormFile file, int usuarioId, DateTime dataArquivado, CancellationToken cancellationToken = default);
        Task<Stream?> OpenReadAsync(string relativePath, CancellationToken cancellationToken = default);
        Task<bool> DeleteAsync(string relativePath, CancellationToken cancellationToken = default);
        string ResolveAbsolutePath(string relativePath);
    }
}
