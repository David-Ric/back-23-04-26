using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PortalGrupoAlyne.Model
{
    public class EmailEnvio
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey("Usuario")]
        public int UsuarioId { get; set; }
        public Usuario? Usuario { get; set; }

        [StringLength(300, ErrorMessage = "inserir no máximo 300 caracteres")]
        public string Email { get; set; } = string.Empty;
    }
}
