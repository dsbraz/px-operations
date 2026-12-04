using System.Net;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using Microsoft.Extensions.DependencyInjection;
using PxOperations.BlazorWasm.Api;
using PxOperations.BlazorWasm.Features.Nps;
using PxOperations.BlazorWasm.Tests.Helpers;
using PxOperations.Ui;

namespace PxOperations.BlazorWasm.Tests.Features.Nps;

public sealed class NpsPublicPageTests : BunitContext, IAsyncLifetime
{
    public NpsPublicPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddPxOperationsUi();
    }

    Task IAsyncLifetime.InitializeAsync() => Task.CompletedTask;

    async Task IAsyncLifetime.DisposeAsync() => await DisposeAsync();

    [Fact]
    public void Complete_portuguese_form_should_render_server_scales_in_the_required_order()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "complete", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, ResponseJson(), HttpStatusCode.Created);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(10, cut.FindAll(".nps-score-scale button").Count);
            Assert.Equal(4, cut.FindAll(".nps-aspect").Count);
            var markup = cut.Markup;
            Assert.True(markup.IndexOf("Comentário", StringComparison.Ordinal) < markup.IndexOf("Qualidade", StringComparison.Ordinal));
            Assert.True(markup.IndexOf("Valor para o negócio", StringComparison.Ordinal) < markup.IndexOf("Nome (opcional)", StringComparison.Ordinal));
            Assert.Contains("Privacidade", markup);
        });

        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Sua resposta foi registrada.", cut.Markup));
    }

    [Theory]
    [InlineData("en", "How likely are you to recommend BRQ?", "Privacy", "Submit response")]
    [InlineData("es", "¿Qué probabilidad hay de que recomiendes BRQ?", "Privacidad", "Enviar respuesta")]
    public void Simplified_form_should_localize_all_text_and_hide_aspects(
        string language,
        string question,
        string privacy,
        string submit)
    {
        var token = Guid.NewGuid();
        RegisterClient(PublicJson(token, "simplified", language, "open"));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains(question, cut.Markup);
            Assert.Contains(privacy, cut.Markup);
            Assert.Contains(submit, cut.Markup);
            Assert.Empty(cut.FindAll(".nps-aspect"));
        });
    }

    [Theory]
    [InlineData("expired", "expirou")]
    [InlineData("closed", "indisponível")]
    [InlineData("waived", "indisponível")]
    [InlineData("already_answered", "já foi respondido")]
    public void Availability_should_render_distinct_final_states(string availability, string expected)
    {
        var token = Guid.NewGuid();
        RegisterClient(PublicJson(token, "simplified", "pt", availability));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(cut.FindAll(".nps-submit"));
    }

    /// <summary>
    /// Link fechado não pode ser beco sem saída: o respondente sabe com quem
    /// falar para receber o link atual, no idioma da pesquisa.
    /// </summary>
    [Theory]
    [InlineData("closed", "pt", "Julia Pereira", "Fale com Julia Pereira para receber o link atual.")]
    [InlineData("waived", "pt", "Julia Pereira", "Fale com Julia Pereira para receber o link atual.")]
    [InlineData("expired", "pt", "Julia Pereira", "Fale com Julia Pereira para receber o link atual.")]
    [InlineData("closed", "pt", null, "Fale com seu contato na BRQ para receber o link atual.")]
    [InlineData("closed", "en", "Julia Pereira", "Please contact Julia Pereira to get the current link.")]
    [InlineData("closed", "es", null, "Habla con tu contacto en BRQ para recibir el enlace actual.")]
    public void Ended_link_should_say_who_to_ask_for_the_current_one(
        string availability,
        string language,
        string? collector,
        string expected)
    {
        var token = Guid.NewGuid();
        var collectorJson = collector is null ? "null" : $"\"{collector}\"";
        RegisterClient(PublicJson(token, "simplified", language, availability).Replace(
            "\"isGeneric\":true",
            $"\"isGeneric\":true,\"collectorName\":{collectorJson}",
            StringComparison.Ordinal));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.Contains(expected, cut.Find(".nps-final-state").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public void Answered_contact_link_should_not_send_the_respondent_after_a_new_link()
    {
        var token = Guid.NewGuid();
        RegisterClient(PublicJson(token, "simplified", "pt", "already_answered").Replace(
            "\"isGeneric\":true",
            "\"isGeneric\":true,\"collectorName\":\"Julia Pereira\"",
            StringComparison.Ordinal));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.Contains("já foi respondido", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Julia Pereira", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// Quem guardou um link genérico que foi regerado cai no link atual, em vez
    /// de ver "indisponível" e desistir.
    /// </summary>
    [Fact]
    public void Replaced_link_should_take_the_respondent_to_the_current_one()
    {
        var replaced = Guid.NewGuid();
        var current = Guid.NewGuid();
        RegisterClient(PublicJson(replaced, "complete", "pt", "replaced").Replace(
            "\"isGeneric\":true",
            $"\"isGeneric\":true,\"replacementToken\":\"{current}\"",
            StringComparison.Ordinal));
        var navigation = Services.GetRequiredService<NavigationManager>();

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, replaced));

        cut.WaitForAssertion(() => Assert.EndsWith($"/nps/{current}", navigation.Uri, StringComparison.Ordinal));
        Assert.DoesNotContain("indisponível", cut.Markup, StringComparison.Ordinal);
    }

    /// <summary>
    /// O link pode ser regerado enquanto o respondente preenche: o envio dá
    /// 409, e a releitura que classifica o conflito também precisa seguir para
    /// o link atual.
    /// </summary>
    [Fact]
    public void Link_replaced_while_the_form_was_open_should_take_the_respondent_to_the_current_one()
    {
        var replaced = Guid.NewGuid();
        var current = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(replaced, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, """{"detail":"NPS dispatch is closed."}""", HttpStatusCode.Conflict);
        handler.AddResponse(HttpMethod.Get, ReplacedJson(replaced, current), HttpStatusCode.OK);
        var navigation = Services.GetRequiredService<NavigationManager>();

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, replaced));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));
        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();

        cut.WaitForAssertion(() => Assert.EndsWith($"/nps/{current}", navigation.Uri, StringComparison.Ordinal));
    }

    /// <summary>
    /// No navegador o roteador troca o token durante o NavigateTo. A carga do
    /// token velho não pode, ao terminar, derrubar o "carregando" da carga nova
    /// e mostrar "indisponível" no meio do caminho.
    /// </summary>
    [Fact]
    public void Redirect_should_keep_loading_until_the_current_link_arrives()
    {
        var replaced = Guid.NewGuid();
        var current = Guid.NewGuid();
        var handler = new SequencedHandler(ReplacedJson(replaced, current));
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        Services.AddKeyedScoped(AnonymousApi.Key, (_, _) => new NpsClient(httpClient));
        var navigation = Services.GetRequiredService<NavigationManager>();
        IRenderedComponent<NpsPublicPage>? cut = null;
        navigation.LocationChanged += (_, _) => cut!.Render(parameters => parameters.Add(page => page.Token, current));

        cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, replaced));

        cut.WaitForAssertion(() => Assert.EndsWith($"/nps/{current}", navigation.Uri, StringComparison.Ordinal));
        Assert.Contains("Carregando...", cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("indisponível", cut.Markup, StringComparison.Ordinal);

        handler.Release(PublicJson(current, "simplified", "pt", "open"));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));
    }

    [Fact]
    public void Invalid_token_should_have_its_own_state()
    {
        var token = Guid.NewGuid();
        RegisterClient("{}", HttpStatusCode.NotFound);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.Contains("Link inválido", cut.Markup));
    }

    [Fact]
    public void Conflict_should_render_the_state_the_server_reports()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, """{"detail":"NPS dispatch is expired."}""", HttpStatusCode.Conflict);
        handler.AddResponse(HttpMethod.Get, PublicJson(token, "simplified", "pt", "expired"), HttpStatusCode.OK);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));

        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();

        cut.WaitForAssertion(() => Assert.Contains("expirou", cut.Markup, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Este e-mail já respondeu", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Conflict_on_a_still_open_survey_should_report_the_duplicate_email()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, """{"detail":"This email already answered this NPS link."}""", HttpStatusCode.Conflict);
        handler.AddResponse(HttpMethod.Get, PublicJson(token, "simplified", "pt", "open"), HttpStatusCode.OK);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));

        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();

        cut.WaitForAssertion(() => Assert.Contains("Este e-mail já respondeu", cut.Markup, StringComparison.Ordinal));
    }

    [Fact]
    public void Load_failure_should_have_its_own_state()
    {
        var token = Guid.NewGuid();
        RegisterClient("{}", HttpStatusCode.InternalServerError);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.Contains("Não foi possível carregar", cut.Markup, StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".nps-submit"));
    }

    [Fact]
    public void Blocked_storage_should_not_keep_the_form_from_rendering()
    {
        var token = Guid.NewGuid();
        RegisterClient(PublicJson(token, "simplified", "pt", "open"));
        JSInterop.Setup<string?>("localStorage.getItem", _ => true)
            .SetException(new JSException("Storage bloqueado."));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));
    }

    [Fact]
    public void Blocked_storage_should_not_hide_a_recorded_response()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, ResponseJson(), HttpStatusCode.Created);
        JSInterop.SetupVoid(invocation => invocation.Identifier == "localStorage.setItem")
            .SetException(new JSException("Storage bloqueado."));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));

        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();

        cut.WaitForAssertion(() => Assert.Contains("Sua resposta foi registrada.", cut.Markup, StringComparison.Ordinal));
        Assert.DoesNotContain("Não foi possível enviar", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Public_form_css_should_use_theme_aware_foundation_tokens_for_every_visual_layer()
    {
        var css = PublicFormCss();

        Assert.Contains("background: var(--color-bg)", css);
        Assert.Contains("background: var(--color-surface-2)", css);
        Assert.Contains("background: var(--color-surface)", css);
        Assert.Contains("border: 1px solid var(--color-border)", css);
        Assert.Contains("color: var(--color-text)", css);

        Assert.DoesNotContain("var(--bg)", css);
        Assert.DoesNotContain("var(--surface)", css);
        Assert.DoesNotContain("var(--text)", css);
        Assert.DoesNotContain("var(--border)", css);
        Assert.DoesNotContain("var(--purple)", css);
        Assert.DoesNotContain("var(--muted)", css);
        Assert.DoesNotContain("var(--red)", css);
    }

    [Fact]
    public void Validity_date_should_be_shown_in_the_operation_timezone()
    {
        var token = Guid.NewGuid();
        // 22/08 01:00Z ainda é 21/08 22:00 na operação: sem converter, o
        // respondente lê um dia a mais de validade do que realmente tem.
        RegisterClient(PublicJson(token, "simplified", "pt", "open")
            .Replace("2026-08-21T12:00:00Z", "2026-08-22T01:00:00Z", StringComparison.Ordinal));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("21/08/2026", cut.Markup, StringComparison.Ordinal);
            Assert.DoesNotContain("22/08/2026", cut.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// aria-pressed precisa do texto "true"/"false": passando bool, o Blazor
    /// omite o atributo quando falso, e a nota escolhida nunca é anunciada.
    /// </summary>
    [Fact]
    public void Score_buttons_should_announce_whether_they_are_pressed()
    {
        var token = Guid.NewGuid();
        RegisterClient(PublicJson(token, "simplified", "pt", "open"));

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".nps-score-scale button")));

        Assert.All(
            cut.FindAll(".nps-score-scale button"),
            button => Assert.Equal("false", button.GetAttribute("aria-pressed")));

        cut.FindAll(".nps-score-scale button")[8].Click();

        Assert.Equal("true", cut.FindAll(".nps-score-scale button")[8].GetAttribute("aria-pressed"));
    }

    /// <summary>
    /// O componente é reaproveitado quando o token muda. Sem zerar o estado, a
    /// confirmação de uma pesquisa já respondida cobre a pesquisa seguinte.
    /// </summary>
    [Fact]
    public void Changing_the_token_should_not_carry_the_previous_answer_over()
    {
        var answered = Guid.NewGuid();
        var fresh = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(answered, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, ResponseJson(), HttpStatusCode.Created);
        handler.AddResponse(HttpMethod.Get, PublicJson(fresh, "simplified", "pt", "open"), HttpStatusCode.OK);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, answered));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));
        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Sua resposta foi registrada.", cut.Markup, StringComparison.Ordinal));

        cut.Render(parameters => parameters.Add(page => page.Token, fresh));

        cut.WaitForAssertion(() =>
        {
            Assert.DoesNotContain("Sua resposta foi registrada.", cut.Markup, StringComparison.Ordinal);
            Assert.NotNull(cut.Find(".nps-submit"));
        });
    }

    /// <summary>
    /// Aspecto que o respondente não pontuou tem que viajar como null. Numa
    /// pesquisa simplificada nenhum é exibido, então os quatro saíam como 0 e o
    /// servidor recusava o envio inteiro com 400 — a pessoa via só o erro
    /// genérico, sem saber que campo consertar.
    /// </summary>
    [Fact]
    public void Simplified_form_should_submit_every_hidden_aspect_as_null()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "simplified", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, ResponseJson(), HttpStatusCode.Created);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nps-submit")));

        cut.Find(".nps-score-scale button").Click();
        cut.Find(".nps-submit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Sua resposta foi registrada.", cut.Markup, StringComparison.Ordinal));

        AssertSubmittedAspects(handler, quality: null, schedule: null, communication: null, businessValue: null);
    }

    /// <summary>
    /// No formato completo os aspectos são opcionais: pontuar só um não pode
    /// mandar 0 nos outros três.
    /// </summary>
    [Fact]
    public void Complete_form_should_submit_the_aspects_left_unrated_as_null()
    {
        var token = Guid.NewGuid();
        var handler = RegisterClient(PublicJson(token, "complete", "pt", "open"));
        handler.AddResponse(HttpMethod.Post, ResponseJson(), HttpStatusCode.Created);

        var cut = Render<NpsPublicPage>(parameters => parameters.Add(page => page.Token, token));
        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".nps-aspect").Count));

        cut.Find(".nps-score-scale button").Click();
        cut.FindAll(".nps-aspect")[0].QuerySelectorAll("button")[2].Click();
        cut.Find(".nps-submit").Click();
        cut.WaitForAssertion(() => Assert.Contains("Sua resposta foi registrada.", cut.Markup, StringComparison.Ordinal));

        AssertSubmittedAspects(handler, quality: 3, schedule: null, communication: null, businessValue: null);
    }

    private static void AssertSubmittedAspects(
        ProjectsTestHelpers.MultiStubHttpMessageHandler handler,
        int? quality,
        int? schedule,
        int? communication,
        int? businessValue)
    {
        var submitted = Assert.Single(
            handler.RequestBodies,
            body => body.Contains("\"score\"", StringComparison.Ordinal));
        using var document = JsonDocument.Parse(submitted);

        var expected = new (string Code, int? Value)[]
        {
            ("quality", quality),
            ("schedule", schedule),
            ("communication", communication),
            ("businessValue", businessValue)
        };
        foreach (var (code, value) in expected)
        {
            var property = document.RootElement.GetProperty(code);
            if (value is null)
            {
                Assert.Equal(JsonValueKind.Null, property.ValueKind);
                continue;
            }

            Assert.Equal(value, property.GetInt32());
        }
    }

    private ProjectsTestHelpers.MultiStubHttpMessageHandler RegisterClient(
        string response,
        HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new ProjectsTestHelpers.MultiStubHttpMessageHandler();
        handler.AddResponse(HttpMethod.Get, response, status);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost/") };
        // A pesquisa pública é respondida por quem não tem conta BRQ: ela usa o
        // client anônimo, sem o handler que exige token.
        Services.AddKeyedScoped(AnonymousApi.Key, (_, _) => new NpsClient(httpClient));
        return handler;
    }

    private static string PublicJson(Guid token, string format, string language, string availability) => $$$"""
        {
          "token":"{{{token}}}","projectId":1,"projectName":"Projeto Público","client":"Cliente", "dispatchId":2,
          "format":"{{{format}}}","language":"{{{language}}}","expiresAt":"2026-08-21T12:00:00Z","availability":"{{{availability}}}","isGeneric":true,
          "scoreScale":{"minimum":1,"maximum":10},
          "aspects":[
            {"code":"quality","label":"Qualidade","scale":{"minimum":1,"maximum":5}},
            {"code":"schedule","label":"Prazo","scale":{"minimum":1,"maximum":5}},
            {"code":"communication","label":"Comunicação","scale":{"minimum":1,"maximum":5}},
            {"code":"businessValue","label":"Valor para o negócio","scale":{"minimum":1,"maximum":5}}
          ]
        }
        """;

    private static string ReplacedJson(Guid replaced, Guid current)
        => PublicJson(replaced, "simplified", "pt", "replaced").Replace(
            "\"isGeneric\":true",
            $"\"isGeneric\":true,\"replacementToken\":\"{current}\"",
            StringComparison.Ordinal);

    /// <summary>Responde a primeira leitura e segura as seguintes até o teste liberar.</summary>
    private sealed class SequencedHandler(string first) : HttpMessageHandler
    {
        private readonly TaskCompletionSource<string> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool answeredFirst;

        public void Release(string json) => pending.SetResult(json);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Cede a vez como uma requisição real: a navegação não pode
            // acontecer antes de o componente terminar a primeira renderização.
            await Task.Yield();
            var json = answeredFirst ? await pending.Task : first;
            answeredFirst = true;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }

    private static string ResponseJson() => """
        {"id":1,"projectId":1,"projectName":"Projeto Público","dispatchId":2,"targetId":3,"contactId":null,"contactName":null,"contactEmail":null,"format":"complete","formatLabel":"Completo","score":10,"classification":"promoter","classificationLabel":"Promotor","quality":null,"schedule":null,"communication":null,"businessValue":null,"comment":null,"respondentName":null,"respondentEmail":null,"submittedAt":"2026-08-01T12:00:00Z"}
        """;

    private static string PublicFormCss()
    {
        var manifestPath = Path.Combine(
            AppContext.BaseDirectory,
            "PxOperations.BlazorWasm.staticwebassets.runtime.json");
        using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var root = manifest.RootElement;
        var asset = root
            .GetProperty("Root")
            .GetProperty("Children")
            .GetProperty("PxOperations.BlazorWasm.styles.css")
            .GetProperty("Asset");
        var contentRoot = root
            .GetProperty("ContentRoots")[asset.GetProperty("ContentRootIndex").GetInt32()]
            .GetString()!;
        var bundle = File.ReadAllText(Path.Combine(contentRoot, asset.GetProperty("SubPath").GetString()!));
        const string marker = "/* /Features/Nps/NpsPublicPage.razor.rz.scp.css */";
        var start = bundle.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(start >= 0, "Seção CSS do formulário público não encontrada.");
        var end = bundle.IndexOf("/* /", start + marker.Length, StringComparison.Ordinal);
        return end < 0 ? bundle[start..] : bundle[start..end];
    }
}
