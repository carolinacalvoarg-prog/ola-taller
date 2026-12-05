namespace OlaCore.Models;

/// <summary>
/// Aviso para un alumno que se muestra en su portal (y opcionalmente se envía por email).
/// Hoy se usa para avisar que se liberó un lugar en una clase.
/// </summary>
public class Notificacion
{
    public int Id { get; set; }
    public int AlumnoId { get; set; }
    public string Tipo { get; set; } = string.Empty; // "lugar_liberado"
    public int? TurnoId { get; set; }
    public DateTime? FechaClase { get; set; }
    public string Mensaje { get; set; } = string.Empty;
    public DateTime FechaCreacion { get; set; }
    public bool Leida { get; set; }
    public bool EmailEnviado { get; set; }

    public Alumno? Alumno { get; set; }
    public Turno? Turno { get; set; }
}
