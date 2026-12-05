namespace OlaCore.Models;

/// <summary>
/// Un dispositivo (celular o navegador) de un alumno que aceptó recibir notificaciones push.
/// Un alumno puede tener varias (celular + compu).
/// </summary>
public class PushSuscripcion
{
    public int Id { get; set; }
    public int AlumnoId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;
    public string? UserAgent { get; set; }
    public DateTime FechaCreacion { get; set; }

    public Alumno? Alumno { get; set; }
}
