using PxOperations.Domain.Abstractions;
using PxOperations.Domain.Exceptions;
using PxOperations.Domain.Projects;
using PxOperations.Domain.Team;

namespace PxOperations.Domain.Nps;

public sealed class NpsCollection : AggregateRoot<int>
{
    private readonly List<Dispatch> _dispatches = [];

    private NpsCollection() : base(default) { }

    public int ProjectId { get; private set; }
    public string? WaiverReason { get; private set; }
    public DateTimeOffset? WaivedAt { get; private set; }
    public bool IsWaived => WaivedAt.HasValue;
    public IReadOnlyCollection<Dispatch> Dispatches => _dispatches.AsReadOnly();

    public static NpsCollection Create(int projectId) => new() { ProjectId = projectId };

    public Dispatch CreateDispatch(
        ProjectStatus projectStatus,
        NpsFormFormat format,
        NpsLanguage language,
        string collectorName,
        IReadOnlyCollection<int> contactIds,
        Guid genericToken,
        IReadOnlyCollection<Guid> contactTokens,
        DateTimeOffset now)
    {
        if (!NpsCollectionPolicy.AwaitsCollection(projectStatus))
        {
            throw new BusinessStateConflictException("Closed projects cannot create NPS dispatches.");
        }

        if (IsWaived)
        {
            throw new BusinessStateConflictException("Waived NPS collections cannot create dispatches.");
        }

        if (!TeamRoster.IsMember(collectorName))
        {
            throw new BusinessRuleValidationException("NPS collector must be a member of the team roster.");
        }

        if (contactIds.Count != contactTokens.Count)
        {
            throw new ArgumentException("A token is required for every contact.", nameof(contactTokens));
        }

        foreach (var open in DispatchesClosedBy(format))
        {
            open.Close(now);
        }

        var dispatch = Dispatch.Create(format, language, collectorName, now);
        dispatch.AddGenericTarget(genericToken, now);

        foreach (var pair in contactIds.Zip(contactTokens))
        {
            dispatch.AddContactTarget(pair.First, pair.Second, now);
        }

        _dispatches.Add(dispatch);
        return dispatch;
    }

    // Um disparo novo encerra os abertos do mesmo formato: o aviso do gerador
    // e o próprio CreateDispatch leem a mesma regra.
    public IReadOnlyList<Dispatch> DispatchesClosedBy(NpsFormFormat format)
        => _dispatches.Where(item => item.IsOpen && item.Format == format).ToArray();

    // Um link genérico encerrado por regeração aponta para o aberto do mesmo
    // formato, que já é o fim da cadeia. Link de contato é pessoal e não
    // herda o de ninguém; dispensada, a coleta não tem link a oferecer.
    public Dispatch? ReplacementFor(DispatchTarget target)
    {
        if (IsWaived || !target.IsGeneric)
        {
            return null;
        }

        // Por referência: Entity compara por Id, e alvos ainda não gravados
        // têm todos o mesmo Id.
        var dispatch = _dispatches.Single(item => item.Targets.Any(candidate => ReferenceEquals(candidate, target)));
        if (dispatch.IsOpen)
        {
            return null;
        }

        return _dispatches.FirstOrDefault(item => item.IsOpen && item.Format == dispatch.Format);
    }

    public void Waive(string reason, DateTimeOffset now)
    {
        if (IsWaived)
        {
            throw new BusinessStateConflictException("NPS collection is already waived.");
        }

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length is 0 or > 500)
        {
            throw new BusinessRuleValidationException("Waiver reason must contain between 1 and 500 characters.");
        }

        foreach (var dispatch in _dispatches.Where(item => item.IsOpen))
        {
            dispatch.Close(now);
        }

        WaiverReason = trimmedReason;
        WaivedAt = now;
    }

    public void Reactivate()
    {
        if (!IsWaived)
        {
            throw new ResourceNotFoundException("NPS collection waiver was not found.");
        }

        WaiverReason = null;
        WaivedAt = null;
    }
}
