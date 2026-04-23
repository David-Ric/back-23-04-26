using System.ComponentModel.DataAnnotations;

namespace PortalGrupoAlyne.Model.Dtos
{
    public class EmailEnvioDto
    {
        [Key]
        public int Id { get; set; }

        public int UsuarioId { get; set; }

        [StringLength(300, ErrorMessage = "inserir no máximo 300 caracteres")]
        public string Email { get; set; } = string.Empty;

        public string? UsuarioUsername { get; set; }
        public string? UsuarioNomeCompleto { get; set; }
    }
}
