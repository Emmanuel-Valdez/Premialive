using LiveContest.Core.Entities;

namespace LiveContest.Core.Exceptions;

public class SlugDuplicadoException : Exception
{
    public SlugDuplicadoException(string slug)
        : base($"Ya existe un organizador con el slug '{slug}'.")
    {
    }
}

public class EmailDuplicadoException : Exception
{
    public EmailDuplicadoException(string email)
        : base($"Ya existe una cuenta con el email '{email}'.")
    {
    }
}

public class RegistroFallidoException : Exception
{
    public RegistroFallidoException(IReadOnlyList<string> errores)
        : base("No se pudo completar el registro.")
    {
        Errores = errores;
    }

    public IReadOnlyList<string> Errores { get; }
}

public class OrganizadorConEventosException : Exception
{
    public OrganizadorConEventosException(int organizadorId)
        : base($"El organizador {organizadorId} tiene eventos asociados.")
    {
    }
}

public class OrganizadorNoEncontradoException : Exception
{
    public OrganizadorNoEncontradoException(int organizadorId)
        : base($"El organizador {organizadorId} no existe.")
    {
    }
}

public class SlugEventoDuplicadoException : Exception
{
    public SlugEventoDuplicadoException(string slug)
        : base($"Ya existe un evento con el slug '{slug}' para este organizador.")
    {
    }
}

public class EventoNoEditableException : Exception
{
    public EventoNoEditableException(EstadoEvento estado)
        : base(estado == EstadoEvento.EnVivo
            ? "No se puede modificar un evento en vivo"
            : $"No se puede modificar un evento en estado '{estado}'.")
    {
    }
}

public class EventoNoEliminableException : Exception
{
    public EventoNoEliminableException(EstadoEvento estado)
        : base($"No se puede eliminar un evento en estado '{estado}'.")
    {
    }
}

public class TransicionInvalidaException : Exception
{
    public TransicionInvalidaException(EstadoEvento desde, EstadoEvento hacia)
        : base($"Transicion invalida de '{desde}' a '{hacia}'.")
    {
    }
}

public class EventoNoEncontradoException : Exception
{
    public EventoNoEncontradoException(int eventoId)
        : base($"Evento {eventoId} no encontrado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class EventoNoDisponibleParaRegistroException : Exception
{
    public EventoNoDisponibleParaRegistroException(int eventoId, EstadoEvento estado)
        : base($"El evento {eventoId} no admite registro en estado '{estado}'.")
    {
        EventoId = eventoId;
        Estado = estado;
    }

    public int EventoId { get; }
    public EstadoEvento Estado { get; }
}

public class ParticipanteEmailDuplicadoException : Exception
{
    public ParticipanteEmailDuplicadoException(int eventoId, string email)
        : base($"Ya existe un participante con el email '{email}' en el evento {eventoId}.")
    {
        EventoId = eventoId;
        Email = email;
    }

    public int EventoId { get; }
    public string Email { get; }
}

public class ParticipanteNoEncontradoException : Exception
{
    public ParticipanteNoEncontradoException(string codigo)
        : base($"Participante con codigo '{codigo}' no encontrado.")
    {
        Codigo = codigo;
    }

    public string Codigo { get; }
}

public class PreguntaNoEncontradaException : Exception
{
    public PreguntaNoEncontradaException(int preguntaId)
        : base($"Pregunta {preguntaId} no encontrada.")
    {
        PreguntaId = preguntaId;
    }

    public int PreguntaId { get; }
}

public class PreguntasCongeladasException : Exception
{
    public PreguntasCongeladasException(int eventoId)
        : base($"Las preguntas del evento {eventoId} estan congeladas.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class SeleccionInsuficienteException : Exception
{
    public SeleccionInsuficienteException(int eventoId, int disponibles, int solicitadas)
        : base($"Seleccion insuficiente para evento {eventoId}: disponibles {disponibles}, solicitadas {solicitadas}.")
    {
        EventoId = eventoId;
        Disponibles = disponibles;
        Solicitadas = solicitadas;
    }

    public int EventoId { get; }
    public int Disponibles { get; }
    public int Solicitadas { get; }
}

public class EventoNoDisponibleException : Exception
{
    public EventoNoDisponibleException(int eventoId, EstadoEvento estado)
        : base($"El evento {eventoId} no admite seleccion en estado '{estado}'.")
    {
        EventoId = eventoId;
        Estado = estado;
    }

    public int EventoId { get; }
    public EstadoEvento Estado { get; }
}

public class OrdenInvalidoException : Exception
{
    public OrdenInvalidoException(string motivo)
        : base(motivo)
    {
    }
}

public class FormatoInvalidoException : Exception
{
    public FormatoInvalidoException(string motivo)
        : base(motivo)
    {
    }
}

public class ArchivoMuyGrandeException : Exception
{
    public ArchivoMuyGrandeException(string motivo)
        : base(motivo)
    {
    }
}

public class ElementoNoEncontradoException : Exception
{
    public ElementoNoEncontradoException(int elementoId)
        : base($"Elemento {elementoId} no encontrado.")
    {
        ElementoId = elementoId;
    }

    public int ElementoId { get; }
}

public class CatalogoNoHabilitadoException : Exception
{
    public CatalogoNoHabilitadoException(int eventoId)
        : base($"El catalogo del evento {eventoId} no esta habilitado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class FavoritosBloqueadosException : Exception
{
    public FavoritosBloqueadosException(int eventoId, EstadoEvento estado)
        : base($"Los favoritos del evento {eventoId} estan bloqueados en estado '{estado}'.")
    {
        EventoId = eventoId;
        Estado = estado;
    }

    public int EventoId { get; }
    public EstadoEvento Estado { get; }
}

public class ElementoNoDisponibleException : Exception
{
    public ElementoNoDisponibleException(int elementoId, string motivo)
        : base(motivo)
    {
        ElementoId = elementoId;
    }

    public int ElementoId { get; }
}

public class ContestStartedException : Exception
{
    public ContestStartedException(int eventoId)
        : base($"El concurso del evento {eventoId} ya inicio, registro bloqueado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class EventoNoEnPreparacionException : Exception
{
    public EventoNoEnPreparacionException(int eventoId, EstadoEvento estado)
        : base($"El evento {eventoId} no esta en preparacion (estado actual: {estado}).")
    {
        EventoId = eventoId;
        Estado = estado;
    }

    public int EventoId { get; }
    public EstadoEvento Estado { get; }
}

public class PreguntasNoCongeladasException : Exception
{
    public PreguntasNoCongeladasException(int eventoId)
        : base($"Las preguntas del evento {eventoId} no estan congeladas.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class SinPreguntasException : Exception
{
    public SinPreguntasException(int eventoId)
        : base($"El evento {eventoId} no tiene preguntas congeladas.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class ContestNotRunningException : Exception
{
    public ContestNotRunningException(int eventoId, string motivo)
        : base(motivo)
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class YaRespondidoException : Exception
{
    public YaRespondidoException(int participanteId, int preguntaId)
        : base($"El participante {participanteId} ya respondio la pregunta {preguntaId}.")
    {
        ParticipanteId = participanteId;
        PreguntaId = preguntaId;
    }

    public int ParticipanteId { get; }
    public int PreguntaId { get; }
}

public class FueraDeTiempoException : Exception
{
    public FueraDeTiempoException(int preguntaId)
        : base($"La pregunta {preguntaId} esta fuera de ventana.")
    {
        PreguntaId = preguntaId;
    }

    public int PreguntaId { get; }
}

public class OpcionInvalidaException : Exception
{
    public OpcionInvalidaException(int opcionIdx, string motivo)
        : base(motivo)
    {
        OpcionIdx = opcionIdx;
    }

    public int OpcionIdx { get; }
}

public class ConcursoNoFinalizadoException : Exception
{
    public ConcursoNoFinalizadoException(int eventoId, EstadoEvento estado)
        : base($"El concurso del evento {eventoId} aun no finalizo (estado: {estado}).")
    {
        EventoId = eventoId;
        Estado = estado;
    }

    public int EventoId { get; }
    public EstadoEvento Estado { get; }
}

public class GanadorNoEncontradoException : Exception
{
    public GanadorNoEncontradoException(int eventoId)
        : base($"No se pudo determinar ganador para el evento {eventoId}.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class ConsueloNoHabilitadoException : Exception
{
    public ConsueloNoHabilitadoException(int eventoId)
        : base($"El evento {eventoId} no tiene consuelo habilitado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class GanadorNoConfirmadoException : Exception
{
    public GanadorNoConfirmadoException(int eventoId)
        : base($"El ganador del evento {eventoId} aun no esta confirmado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class YaSorteadoException : Exception
{
    public YaSorteadoException(int eventoId)
        : base($"El evento {eventoId} ya tiene sorteo de consuelo.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class SinElegiblesException : Exception
{
    public SinElegiblesException(int eventoId)
        : base($"No hay elegibles para consuelo en evento {eventoId}.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class EventoArchivadoException : Exception
{
    public EventoArchivadoException(int eventoId)
        : base($"El evento {eventoId} esta archivado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class PremioNoEncontradoException : Exception
{
    public PremioNoEncontradoException(int premioId)
        : base($"Premio {premioId} no encontrado.")
    {
        PremioId = premioId;
    }

    public int PremioId { get; }
}

public class TransicionInvalidaPremioException : Exception
{
    public TransicionInvalidaPremioException(EstadoPremio desde, EstadoPremio hacia)
        : base($"Transicion invalida de '{desde}' a '{hacia}'.")
    {
        Desde = desde;
        Hacia = hacia;
    }

    public EstadoPremio Desde { get; }
    public EstadoPremio Hacia { get; }
}

public class PremiosNoConfirmadosException : Exception
{
    public PremiosNoConfirmadosException(int eventoId)
        : base($"El evento {eventoId} no tiene ganador confirmado.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}

public class ConsueloPendienteException : Exception
{
    public ConsueloPendienteException(int eventoId)
        : base($"El evento {eventoId} tiene consuelo pendiente.")
    {
        EventoId = eventoId;
    }

    public int EventoId { get; }
}
