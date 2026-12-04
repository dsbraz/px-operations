using System.Globalization;
using Microsoft.AspNetCore.Components;
using PxOperations.BlazorWasm.Api;

namespace PxOperations.BlazorWasm.Features.Nps;

public partial class NpsDispatchFormModal : ComponentBase
{
    [Parameter] public bool Open { get; set; }
    [Parameter] public EventCallback<bool> OpenChanged { get; set; }
    [Parameter] public string? Description { get; set; }
    /// <summary>A carteira inteira: quem não pode receber link vem com o motivo.</summary>
    [Parameter] public IReadOnlyList<NpsDispatchCandidateView> Candidates { get; set; } = [];

    [Parameter] public int ProjectId { get; set; }
    [Parameter] public EventCallback<int> ProjectIdChanged { get; set; }
    [Parameter] public string Format { get; set; } = "complete";
    [Parameter] public EventCallback<string> FormatChanged { get; set; }
    [Parameter] public IReadOnlyList<TeamMemberView> TeamMembers { get; set; } = [];
    [Parameter] public string? CollectorName { get; set; }
    [Parameter] public EventCallback<string?> CollectorNameChanged { get; set; }
    [Parameter] public string Language { get; set; } = "pt";
    [Parameter] public EventCallback<string> LanguageChanged { get; set; }

    /// <summary>Nulo até o disparo existir; a partir daí o diálogo vira o passo 2.</summary>
    [Parameter] public NpsDispatchDetailView? Created { get; set; }

    [Parameter] public string LinkUrl { get; set; } = string.Empty;
    [Parameter] public string SuggestedMessage { get; set; } = string.Empty;
    /// <summary>
    /// Trava o envio enquanto o POST está em voo: dois cliques criariam dois
    /// disparos do mesmo formato e o segundo bateria no índice único.
    /// </summary>
    [Parameter] public bool IsSubmitting { get; set; }

    [Parameter] public string? ActionError { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }
    [Parameter] public EventCallback OnSubmit { get; set; }
    [Parameter] public EventCallback<string> OnCopy { get; set; }
    [Parameter] public EventCallback<int> OnReactivate { get; set; }

    private const string AvailableCode = "available";

    private IEnumerable<NpsDispatchCandidateView> AvailableCandidates
        => Candidates.Where(candidate => candidate.Availability.Code == AvailableCode);

    private IEnumerable<NpsDispatchCandidateView> UnavailableCandidates
        => Candidates.Where(candidate => candidate.Availability.Code != AvailableCode);

    private NpsDispatchCandidateView? Selected => Candidates.FirstOrDefault(candidate => candidate.Id == ProjectId);

    private bool SelectedIsBlocked => Selected is not null && Selected.Availability.Code != AvailableCode;

    private bool SelectedCanBeReactivated => Selected?.Waiver is not null && Selected.Availability.Code == "waived";

    private string BlockedMessage => Selected switch
    {
        { Availability.Code: "waived", Waiver: { } waiver } =>
            $"Coleta dispensada em {NpsTimeDisplay.Date(waiver.WaivedAt)} — {waiver.Reason}",
        { Availability.Code: "project_closed" } => "Projeto encerrado. Para coletar, reabra o projeto em Projetos.",
        { Availability.Label: var label } => label,
        _ => string.Empty
    };

    // O servidor manda os links que um disparo de cada formato encerraria;
    // aqui só se escolhe o do formato selecionado.
    private NpsReplaceableLinkView? ReplacedLink
        => Selected?.ReplaceableLinks.FirstOrDefault(link => link.Format == Format);

    private string ReplacementMessage => ReplacedLink is { } link
        ? $"Já existe um link {link.FormatLabel} gerado em {NpsTimeDisplay.Date(link.CreatedAt)} ({ResponsesLabel(link.ResponsesCount)}). "
          + "Gerar outro encerra esse link — quem abrir o antigo será levado ao novo."
          + (link.ResponsesCount > 0 ? " As respostas já recebidas continuam valendo." : string.Empty)
        : string.Empty;

    private bool replacementAcknowledged;
    private (bool Open, int ProjectId, string Format) acknowledgedFor;

    private bool CanSubmit => Selected?.Availability.Code == AvailableCode
        && (ReplacedLink is null || replacementAcknowledged)
        && !string.IsNullOrEmpty(CollectorName)
        && !IsSubmitting;

    // A confirmação vale para uma abertura do diálogo, um projeto e um
    // formato: mudar qualquer um pede para ler o aviso de novo.
    protected override void OnParametersSet()
    {
        if (acknowledgedFor == (Open, ProjectId, Format))
        {
            return;
        }

        acknowledgedFor = (Open, ProjectId, Format);
        replacementAcknowledged = false;
    }

    private static string ResponsesLabel(int count) => count switch
    {
        0 => "sem respostas",
        1 => "1 resposta",
        _ => $"{count} respostas"
    };

    private void AcknowledgeReplacement(ChangeEventArgs args)
        => replacementAcknowledged = args.Value is true;

    private Task CollectorChanged(ChangeEventArgs args)
        => CollectorNameChanged.InvokeAsync(string.IsNullOrEmpty(args.Value?.ToString()) ? null : args.Value.ToString());

    private Task ProjectChanged(ChangeEventArgs args)
        => ProjectIdChanged.InvokeAsync(
            int.TryParse(args.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0);
}
