using System.ComponentModel.DataAnnotations;

namespace PortalGrupoAlyne.Model.Dtos
{
    public class ConfiguracaoDto
    {
        [Key]
        public int Id { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? SankhyaServidor { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? SankhyaUsuario { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? SankhyaSenha { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? SankhyaUsuarioRD { get; set; }

        [StringLength(60, ErrorMessage = "inserir no máximo 60 caracteres")]
        public string? SankhyaSenhaRD { get; set; }

        [StringLength(10, ErrorMessage = "inserir no máximo 10 caracteres")]
        public string? SankhyaLoginModelo { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaUrlToken { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaToken { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaClientId { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaClientIdRD { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaSecret { get; set; }

        [StringLength(255, ErrorMessage = "inserir no máximo 255 caracteres")]
        public string? SankhyaGatewayServidor { get; set; }

        public int Envio { get; set; } = 0;

        public DateTime? AtualizadoEm { get; set; }
        public int? TempoSessao { get; set; }
        public string? Versao { get; set; }
        [StringLength(5, ErrorMessage = "inserir no máximo 5 caracteres")]
        public string? Hr_Receber_Dados { get; set; }
    }
}
