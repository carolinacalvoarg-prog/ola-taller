namespace OlaCore.Models;

public class Inscripcion
{
    public int Id { get; set; }
    public int AlumnoId { get; set; }
    public int TurnoId { get; set; }
    public DateTime FechaInscripcion { get; set; }
    public bool Activa { get; set; }

    // Vigencia (opcional): desde qué fecha y hasta qué fecha (inclusive) el alumno va a esta clase.
    // Null = sin límite. Permite programar cambios de clase por adelantado.
    public DateTime? FechaDesde { get; set; }
    public DateTime? FechaHasta { get; set; }

    // Relaciones
    public Alumno? Alumno { get; set; }
    public Turno? Turno { get; set; }
    public ICollection<AusenciaProgramada> AusenciasProgramadas { get; set; } = new List<AusenciaProgramada>();
}
