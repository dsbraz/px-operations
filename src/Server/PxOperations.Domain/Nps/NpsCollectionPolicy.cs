using PxOperations.Domain.Projects;

namespace PxOperations.Domain.Nps;

public static class NpsCollectionPolicy
{
    public const int LinkValidityDays = 20;
    public const int ExpirationWarningDays = 5;
    public const int RecollectionDays = 45;
    public const int OverdueDays = 90;

    public static bool IsExpired(DateTimeOffset expiresAt, DateTimeOffset now) => now >= expiresAt;

    public static bool IsExpiringSoon(DateTimeOffset expiresAt, DateTimeOffset now)
        => !IsExpired(expiresAt, now) && expiresAt <= now.AddDays(ExpirationWarningDays);

    public static NpsCollectionStage DetermineStage(
        bool isWaived,
        IReadOnlyCollection<NpsOpenDispatchState> openDispatches,
        DateTimeOffset? lastResponseAt,
        DateTimeOffset now)
    {
        if (isWaived)
        {
            return NpsCollectionStage.Waived;
        }

        if (openDispatches.Any(dispatch => !dispatch.HasResponses))
        {
            return NpsCollectionStage.AwaitingResponse;
        }

        if (openDispatches.Count == 0)
        {
            return NpsCollectionStage.NoLink;
        }

        return lastResponseAt < now.AddDays(-RecollectionDays)
            ? NpsCollectionStage.Recollection
            : NpsCollectionStage.Current;
    }

    // Projeto encerrado não tem mais relacionamento a medir: sai da coleta,
    // mas o que já foi respondido continua valendo nos resultados.
    public static bool AwaitsCollection(ProjectStatus projectStatus) => projectStatus != ProjectStatus.Closed;

    // Encerrado vem antes da dispensa: reativar a coleta não destravaria o
    // link de um projeto que já não aguarda coleta.
    public static NpsDispatchAvailability DispatchAvailability(ProjectStatus projectStatus, bool isWaived)
    {
        if (!AwaitsCollection(projectStatus))
        {
            return NpsDispatchAvailability.ProjectClosed;
        }

        return isWaived ? NpsDispatchAvailability.Waived : NpsDispatchAvailability.Available;
    }

    // Disparos gerados antes da escolha do responsável não guardam quem
    // coletou: quem responde pelo projeto é o melhor palpite. Sem disparo,
    // ninguém coletou ainda.
    public static string? CollectorName(bool hasDispatch, string? dispatchCollectorName, string? projectDeliveryManager)
        => hasDispatch ? dispatchCollectorName ?? projectDeliveryManager : null;

    public static bool IsOverdue(
        ProjectStatus projectStatus,
        bool isWaived,
        bool hasOpenDispatch,
        DateTimeOffset? lastResponseAt,
        DateTimeOffset now)
        => AwaitsCollection(projectStatus) &&
           !isWaived &&
           !hasOpenDispatch &&
           (!lastResponseAt.HasValue || lastResponseAt.Value <= now.AddDays(-OverdueDays));

    public static NpsPrimaryAction? DeterminePrimaryAction(
        NpsCollectionStage stage,
        IReadOnlyCollection<NpsOpenDispatchState> openDispatches,
        NpsFormFormat? mostRecentFormat,
        DateTimeOffset now)
    {
        if (stage == NpsCollectionStage.Waived)
        {
            return new NpsPrimaryAction(NpsPrimaryActionKind.Reactivate, null, null);
        }

        if (stage == NpsCollectionStage.NoLink)
        {
            return new NpsPrimaryAction(NpsPrimaryActionKind.GenerateLink, NpsFormFormat.Complete, null);
        }

        if (stage == NpsCollectionStage.Recollection)
        {
            return new NpsPrimaryAction(
                NpsPrimaryActionKind.GenerateLink,
                mostRecentFormat ?? NpsFormFormat.Complete,
                null);
        }

        if (stage != NpsCollectionStage.AwaitingResponse)
        {
            return null;
        }

        // O estágio é sobre o disparo que ainda não foi respondido: um link já
        // respondido não precisa ser regerado nem recopiado, mesmo que tenha
        // vencido antes dos demais.
        var pending = openDispatches.Where(dispatch => !dispatch.HasResponses).ToArray();
        if (pending.Length == 0)
        {
            return null;
        }

        var expired = pending
            .Where(dispatch => IsExpired(dispatch.ExpiresAt, now))
            .OrderBy(dispatch => dispatch.ExpiresAt)
            .FirstOrDefault();
        if (expired is not null)
        {
            return new NpsPrimaryAction(NpsPrimaryActionKind.GenerateLink, expired.Format, expired.DispatchId);
        }

        var closest = pending.OrderBy(dispatch => dispatch.ExpiresAt).First();
        return new NpsPrimaryAction(NpsPrimaryActionKind.CopyLink, closest.Format, closest.DispatchId);
    }
}
