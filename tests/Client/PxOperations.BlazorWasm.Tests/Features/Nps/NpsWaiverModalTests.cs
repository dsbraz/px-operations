using Bunit;
using PxOperations.BlazorWasm.Api;
using PxOperations.BlazorWasm.Features.Nps;

namespace PxOperations.BlazorWasm.Tests.Features.Nps;

public sealed class NpsWaiverModalTests : BunitContext
{
    public NpsWaiverModalTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Waiver_should_say_it_stops_the_collection_and_refuses_new_responses()
    {
        var cut = Render<NpsWaiverModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Project, Project("no_link")));

        Assert.Contains(
            "Dispensar interrompe a coleta e fecha os links abertos; novas respostas serão recusadas. É reversível.",
            cut.Markup,
            StringComparison.Ordinal);
        Assert.Empty(cut.FindAll(".nps-waiver-notice"));
    }

    /// <summary>
    /// Num caso real a dispensa foi usada com o motivo "Já coletado". Projeto
    /// respondido já fica "Em dia" sozinho; dispensar só fechou o link.
    /// </summary>
    [Fact]
    public void Project_already_current_should_be_told_a_waiver_is_not_needed()
    {
        var cut = Render<NpsWaiverModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Project, Project("current"))
            .Add(modal => modal.Reason, "Já coletado"));

        Assert.Contains(
            "Este projeto já está em dia — não é preciso dispensar para marcar a coleta como concluída.",
            cut.Find(".nps-waiver-notice").TextContent,
            StringComparison.Ordinal);
        // O aviso orienta, não bloqueia: há dispensa legítima de projeto em dia.
        Assert.False(cut.Find(".nps-waiver-confirm").HasAttribute("disabled"));
    }

    [Fact]
    public void Open_links_should_be_warned_that_they_stop_accepting_responses()
    {
        var project = Project("awaiting_response");
        project.ActiveLinks = [new NpsLinkView { DispatchId = 1, Format = "complete", FormatLabel = "Completo" }];

        var cut = Render<NpsWaiverModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Project, project));

        Assert.Contains(
            "Os links abertos deste projeto deixam de aceitar respostas na hora.",
            cut.Find(".nps-waiver-notice").TextContent,
            StringComparison.Ordinal);
    }

    private static NpsProjectView Project(string stage) => new()
    {
        Id = 1,
        Name = "Projeto ativo",
        Stage = new NpsBadgeView { Code = stage, Label = stage, Tone = "neutral" },
        ActiveLinks = []
    };
}
