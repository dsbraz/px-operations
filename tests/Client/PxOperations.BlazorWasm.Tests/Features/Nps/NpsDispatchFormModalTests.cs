using Bunit;
using PxOperations.BlazorWasm.Api;
using PxOperations.BlazorWasm.Features.Nps;
using PxOperations.BlazorWasm.Tests.Helpers;

namespace PxOperations.BlazorWasm.Tests.Features.Nps;

public sealed class NpsDispatchFormModalTests : BunitContext
{
    public NpsDispatchFormModalTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void Submit_should_be_blocked_while_the_dispatch_is_in_flight()
    {
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates())
            .Add(modal => modal.ProjectId, 1)
            .Add(modal => modal.IsSubmitting, true));

        Assert.True(cut.Find(".nps-create-submit").HasAttribute("disabled"));
    }

    [Fact]
    public void Submit_should_be_available_once_a_project_and_a_collector_are_chosen()
    {
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates())
            .Add(modal => modal.ProjectId, 1)
            .Add(modal => modal.CollectorName, "Julia Pereira"));

        Assert.False(cut.Find(".nps-create-submit").HasAttribute("disabled"));
    }

    [Fact]
    public void Submit_should_wait_for_the_collector()
    {
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates())
            .Add(modal => modal.ProjectId, 1));

        Assert.True(cut.Find(".nps-create-submit").HasAttribute("disabled"));
    }

    /// <summary>
    /// Projeto dispensado ou encerrado não some do seletor: aparece separado,
    /// com o motivo, para ninguém precisar abrir chamado perguntando onde foi.
    /// </summary>
    [Fact]
    public void Unavailable_projects_should_be_listed_apart_with_the_reason()
    {
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates()));

        var groups = cut.FindAll(".nps-create-project optgroup");
        Assert.Equal(new[] { "Disponíveis", "Indisponíveis" }, groups.Select(group => group.GetAttribute("label")));
        Assert.Equal(new[] { "Projeto ativo" }, groups[0].QuerySelectorAll("option").Select(option => option.TextContent.Trim()));
        Assert.Equal(
            new[] { "Projeto dispensado — Coleta dispensada", "Projeto encerrado — Projeto encerrado" },
            groups[1].QuerySelectorAll("option").Select(option => option.TextContent.Trim()));
    }

    [Fact]
    public void Waived_project_should_explain_the_waiver_and_offer_reactivation()
    {
        int? reactivated = null;
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates())
            .Add(modal => modal.ProjectId, 2)
            .Add(modal => modal.CollectorName, "Julia Pereira")
            .Add(modal => modal.OnReactivate, id => reactivated = id));

        var notice = cut.Find(".nps-create-blocked");
        Assert.Contains("Coleta dispensada em 29/10/2026", notice.TextContent);
        Assert.Contains("Já coletado", notice.TextContent);
        Assert.True(cut.Find(".nps-create-submit").HasAttribute("disabled"));

        notice.QuerySelector("button")!.Click();

        Assert.Equal(2, reactivated);
    }

    [Fact]
    public void Closed_project_should_point_to_the_projects_screen_without_reactivation()
    {
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.Candidates, Candidates())
            .Add(modal => modal.ProjectId, 3)
            .Add(modal => modal.CollectorName, "Julia Pereira"));

        var notice = cut.Find(".nps-create-blocked");
        Assert.Contains("Projeto encerrado. Para coletar, reabra o projeto em Projetos.", notice.TextContent);
        Assert.Null(notice.QuerySelector("button"));
        Assert.True(cut.Find(".nps-create-submit").HasAttribute("disabled"));
    }

    /// <summary>
    /// Quem gera o NPS pode ser de qualquer área, inclusive Sales, que não
    /// responde por projeto.
    /// </summary>
    [Fact]
    public void Collector_should_be_chosen_among_every_team_member()
    {
        string? reported = null;
        var cut = Render<NpsDispatchFormModal>(parameters => parameters
            .Add(modal => modal.Open, true)
            .Add(modal => modal.TeamMembers, TeamTestHelpers.TeamMembers())
            .Add(modal => modal.CollectorNameChanged, name => reported = name));

        var select = cut.Find(".nps-create-collector");
        Assert.Equal("Responsável pela coleta", select.ParentElement!.QuerySelector("span")!.TextContent.Trim());
        Assert.Equal(
            new[] { "", "Denise Santos", "Julia Pereira", "Pedro Vieira" },
            TeamTestHelpers.OptionValues(select));

        select.Change("Julia Pereira");

        Assert.Equal("Julia Pereira", reported);
    }

    private static IReadOnlyList<NpsDispatchCandidateView> Candidates() =>
    [
        Candidate(1, "Projeto ativo", "available", "Disponível"),
        Candidate(2, "Projeto dispensado", "waived", "Coleta dispensada", new NpsWaiverView
        {
            Reason = "Já coletado",
            WaivedAt = new DateTimeOffset(2026, 10, 29, 12, 42, 0, TimeSpan.Zero)
        }),
        Candidate(3, "Projeto encerrado", "project_closed", "Projeto encerrado")
    ];

    private static NpsDispatchCandidateView Candidate(int id, string name, string code, string label, NpsWaiverView? waiver = null)
        => new()
        {
            Id = id,
            Name = name,
            Availability = new NpsBadgeView { Code = code, Label = label, Tone = "neutral" },
            Waiver = waiver,
            ReplaceableLinks = []
        };
}
