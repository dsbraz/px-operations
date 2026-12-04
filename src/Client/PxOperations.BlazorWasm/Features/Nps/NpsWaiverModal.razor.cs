using Microsoft.AspNetCore.Components;
using PxOperations.BlazorWasm.Api;

namespace PxOperations.BlazorWasm.Features.Nps;

public partial class NpsWaiverModal : ComponentBase
{
    [Parameter] public bool Open { get; set; }
    [Parameter] public EventCallback<bool> OpenChanged { get; set; }
    [Parameter] public string Reason { get; set; } = string.Empty;
    [Parameter] public EventCallback<string> ReasonChanged { get; set; }
    [Parameter] public string? ActionError { get; set; }
    [Parameter] public EventCallback OnCancel { get; set; }
    [Parameter] public EventCallback OnConfirm { get; set; }
    /// <summary>O projeto do card: o estágio e os links vêm do servidor.</summary>
    [Parameter] public NpsProjectView? Project { get; set; }

    // Avisos, não bloqueios: lembram o que a dispensa faz antes de confirmar.
    private IReadOnlyList<string> Notices
    {
        get
        {
            var notices = new List<string>();
            if (Project?.Stage.Code == "current")
            {
                notices.Add("Este projeto já está em dia — não é preciso dispensar para marcar a coleta como concluída.");
            }

            if (Project?.ActiveLinks.Count > 0)
            {
                notices.Add("Os links abertos deste projeto deixam de aceitar respostas na hora.");
            }

            return notices;
        }
    }
}
