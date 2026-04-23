using System.ComponentModel.DataAnnotations;

namespace PortalGrupoAlyne.Model
{
    public class GestaoDocumento
    {
        [Key]
        public int Id { get; set; }
        public int UsuarioId { get; set; }
        public int GrupoUsuarioId { get; set; }

        [StringLength(500)]
        public string Url { get; set; } = string.Empty;

        [StringLength(260)]
        public string NomeArquivo { get; set; } = string.Empty;

        [StringLength(120)]
        public string ContentType { get; set; } = "application/octet-stream";
        public long TamanhoBytes { get; set; }
        public DateTime DataArquivado { get; set; } = DateTime.UtcNow;
    }
}
