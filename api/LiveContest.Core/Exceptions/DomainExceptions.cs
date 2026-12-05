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
