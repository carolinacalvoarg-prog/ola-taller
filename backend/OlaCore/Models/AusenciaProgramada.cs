namespace OlaCore.Models;

/// <summary>
/// Indica que el alumno no asistirá a una clase en una fecha concreta (próximas ausencias).
/// </summary>
public class AusenciaProgramada
{
    public int Id { get; set; }
    public int InscripcionId { get; set; }
    public DateTime Fecha { get; set; }

    /// <summary>
    /// true si la cancelación se hizo con la anticipación requerida y sumó una clase a recuperar.
    /// false si se canceló tarde: el lugar se libera pero no hay recuperación.
    /// </summary>
    public bool GeneraRecuperacion { get; set; } = true;

    public Inscripcion? Inscripcion { get; set; }
}
