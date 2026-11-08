using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Azure.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using PizzaFactory.Domain.Recipes;

namespace PizzaFactory.Stage;

/// <summary>What the audio said, and how long it was.</summary>
public sealed record Transcript(string Text, TimeSpan Duration);

public interface IStageTranscriber
{
    Task<Transcript> TranscribeAsync(byte[] audio, CancellationToken cancellationToken = default);
}

/// <summary>
/// Azure AI Speech fast transcription with an Entra token (needs an AI Services account with a
/// custom subdomain). The phrase list biases it towards the menu and the names on stage —
/// "Diavolo" stays Diavolo, Giuseppe stays Giuseppe.
/// </summary>
public sealed class FastTranscriber(HttpClient http, TokenCredential credential, StageOptions options) : IStageTranscriber
{
    private static readonly string[] Scope = ["https://cognitiveservices.azure.com/.default"];

    public async Task<Transcript> TranscribeAsync(byte[] audio, CancellationToken cancellationToken = default)
    {
        var endpoint = options.SpeechEndpoint ?? throw new InvalidOperationException("Stage:SpeechEndpoint is not set.");
        var token = await credential.GetTokenAsync(new TokenRequestContext(Scope), cancellationToken);

        var phrases = RecipeCatalog.Menu.Concat(["Giuseppe", "Pizza", "Trattoria"]).Concat(options.ExtraPhrases).Distinct().ToArray();
        var definition = JsonSerializer.Serialize(new { locales = new[] { options.SpeechLocale }, phraseList = new { phrases, biasingWeight = 5 } });

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(audio), "audio", "order" },
            { new StringContent(definition, Encoding.UTF8, "application/json"), "definition" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, "speechtotext/transcriptions:transcribe?api-version=2025-10-15")) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        using var response = await http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"speech HTTP {(int)response.StatusCode}: {body[..Math.Min(body.Length, 300)]}");
        }

        using var doc = JsonDocument.Parse(body);
        var text = doc.RootElement.TryGetProperty("combinedPhrases", out var combined)
            ? string.Join(' ', combined.EnumerateArray().Select(p => p.GetProperty("text").GetString())).Trim()
            : "";
        var ms = doc.RootElement.TryGetProperty("durationMilliseconds", out var d) ? d.GetInt32() : 0;
        return new Transcript(text, TimeSpan.FromMilliseconds(ms));
    }
}

/// <summary>An order as Giuseppe read it from a sentence. Pizza is a menu name or null (nothing heard).</summary>
public sealed record OrderReading(string? Pizza, int Amount, string? GuestFirstName, string? GiuseppeLine);

public interface IStageOrderReader
{
    Task<OrderReading> ReadAsync(string transcript, CancellationToken cancellationToken = default);
}

/// <summary>
/// Reads the order without a model: the menu by name (with the usual misspellings), the amount
/// from a number word, the guest from "für X", "X hätte gern" and friends. The fallback when the
/// model is slow or gone — on stage, a pizza for "our guest" beats a spinner.
/// </summary>
public sealed partial class HeuristicOrderReader : IStageOrderReader
{
    private static readonly (string Pizza, string[] Hints)[] Aliases =
    [
        ("Margherita", ["margherita", "margarita", "margerita", "margaritha"]),
        ("Diavolo", ["diavolo", "diabolo", "diavola", "teufel"]),
        ("Hawaii", ["hawaii", "hawai", "havaii", "ananas"]),
    ];

    private static readonly Dictionary<string, int> Numbers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eine"] = 1, ["einen"] = 1, ["ein"] = 1, ["1"] = 1, ["zwei"] = 2, ["2"] = 2, ["drei"] = 3, ["3"] = 3,
    };

    private static readonly HashSet<string> Fillers = new(StringComparer.OrdinalIgnoreCase)
    {
        "pizza", "pizzen", "pizze", "stück", "mal", "x",
    };

    // words that look like names at the start of a sentence but are not
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hallo", "Hey", "Giuseppe", "Pizza", "Bitte", "Die", "Der", "Das", "Und", "Ich", "Wir", "Sie", "Er", "Eine", "Einen",
        "Thomas", "Thomy", "Herr", "Frau", "Dame", "Herrn", "Reihe", "Vorne", "Hinten", "Dort", "Da", "Gast", "Gäste",
        "Kollege", "Kollegin", "Mann", "Junge", "Mädchen", "Publikum", "Saal", "Bühne", "Hier", "Also", "So", "Ja", "Nein",
        "Margherita", "Diavolo", "Hawaii", "Prosciutto", "Funghi", "Tonno", "Al",
    };

    public Task<OrderReading> ReadAsync(string transcript, CancellationToken cancellationToken = default) =>
        Task.FromResult(Read(transcript));

    public static OrderReading Read(string transcript)
    {
        var text = transcript ?? "";
        var lower = text.ToLowerInvariant();
        var pizza = Aliases
            .Select(a => (a.Pizza, At: a.Hints.Select(h => lower.IndexOf(h, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(-1).Min()))
            .Where(x => x.At >= 0)
            .OrderBy(x => x.At)
            .Select(x => x.Pizza)
            .FirstOrDefault()
            ?? RecipeCatalog.Menu.FirstOrDefault(m => lower.Contains(m.ToLowerInvariant(), StringComparison.Ordinal));

        var amount = 1;
        if (pizza is not null)
        {
            var before = lower[..Math.Max(0, lower.IndexOf(pizza.ToLowerInvariant()[..4], StringComparison.Ordinal))];
            // "2 Pizza Hawaii", "zwei Stück Margherita": filler words sit between the number and the
            // pizza (Frontier Wien opener, 2026-11-08; the reader used to see only "pizza" and say 1)
            var number = before.Split([' ', ',', '.'], StringSplitOptions.RemoveEmptyEntries)
                .Reverse()
                .SkipWhile(w => Fillers.Contains(w))
                .FirstOrDefault();
            if (number is not null && Numbers.TryGetValue(number, out var n))
            {
                amount = n;
            }
        }

        return new OrderReading(pizza, amount, GuestIn(text), null);
    }

    private static string? GuestIn(string text)
    {
        // "für Stefan", "heißt Anna": the name follows the word
        foreach (var pattern in (Regex[])[ForName(), NameIs()])
        {
            foreach (Match m in pattern.Matches(text))
            {
                if (Valid(m.Groups["n"].Value))
                {
                    return m.Groups["n"].Value;
                }
            }
        }

        // "die Maria in der dritten Reihe hätte gern": the last name-like word before the verb
        return NameWants().Matches(text).Select(m => m.Groups["n"].Value).LastOrDefault(Valid);
    }

    private static bool Valid(string name) => name.Length > 1 && !NotNames.Contains(name);

    [GeneratedRegex(@"\b(?i:für)\s+(?:(?i:die|den|der|unseren|unsere|unserem)\s+)?(?<n>\p{Lu}\p{Ll}+)", RegexOptions.CultureInvariant)]
    private static partial Regex ForName();

    [GeneratedRegex(@"\b(?<n>\p{Lu}\p{Ll}+)(?=,?\s+(?:\S+\s+){0,5}?(?:hätte|möchte|will|nimmt|bekommt|kriegt|wünscht|hätt)\b)", RegexOptions.CultureInvariant)]
    private static partial Regex NameWants();

    [GeneratedRegex(@"\b(?:heißt|heisst|name ist)\s+(?<n>\p{Lu}\p{Ll}+)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex NameIs();
}

/// <summary>
/// Giuseppe reads the sentence with the model, structured output only, and the heuristic reader
/// checks his homework: a pizza that is not on the menu is no pizza, a name that is the
/// presenter's is no guest. If the model fails or takes too long, the heuristic answers alone.
/// </summary>
public sealed class ModelOrderReader(IChatClient chat, ILogger<ModelOrderReader> logger, TimeSpan? timeout = null) : IStageOrderReader
{
    private static readonly string Instructions = $"""
        Du bist Giuseppe, der Pizzaiolo der Trattoria Giuseppe. Ein Moderator steht auf einer Konferenzbühne,
        fragt jemanden im Publikum nach einer Pizza und spricht die Bestellung selbst ins Telefon.
        Der Sprecher ist der Moderator (Thomas, auch Thomy) - nie der Gast.
        Lies aus dem Satz:
        - pizza: genau einer von [{string.Join(", ", RecipeCatalog.Menu)}]; Hörfehler korrigieren (Diabolo -> Diavolo); null, wenn keine Pizza bestellt wurde.
        - amount: 1 bis 3, Standard 1.
        - guestFirstName: nur der Vorname des Gastes, wie genannt; null, wenn kein Name fällt. Nie "Thomas" oder "Thomy".
        - giuseppeLine: ein warmer, kurzer Satz von Giuseppe an den Gast, Deutsch, gern mit einem italienischen Wort,
          höchstens 100 Zeichen, nennt den Vornamen, keine Anspielung auf Aussehen oder Person, kein Emoji.
        Antworte nur mit dem JSON-Objekt.
        """;

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(6);

    public async Task<OrderReading> ReadAsync(string transcript, CancellationToken cancellationToken = default)
    {
        var fallback = HeuristicOrderReader.Read(transcript);
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(_timeout);
            var response = await chat.GetResponseAsync<OrderReading>(
                [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, transcript)],
                cancellationToken: cts.Token);
            if (!response.TryGetResult(out var read) || read is null)
            {
                return fallback;
            }

            var pizza = read.Pizza is { } p ? RecipeCatalog.FindPizza(p)?.Name : null;
            var guest = read.GuestFirstName is { } g && !g.Equals("Thomas", StringComparison.OrdinalIgnoreCase) && !g.Equals("Thomy", StringComparison.OrdinalIgnoreCase)
                ? g.Trim()
                : null;
            return new OrderReading(
                pizza ?? fallback.Pizza,
                Math.Clamp(read.Amount, 1, 3),
                guest ?? fallback.GuestFirstName,
                Trim(read.GiuseppeLine, 120));
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Giuseppe could not read the order with the model; the heuristic reads it");
            return fallback;
        }
    }

    private static string? Trim(string? s, int max) => StageText.Clean(s, max);
}

/// <summary>Model text for a projector: no emoji, no broken surrogates, no control characters, a sane length.</summary>
public static class StageText
{
    public static string? Clean(string? text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var kept = new System.Text.StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value > 0xFFFF || rune == Rune.ReplacementChar || category is UnicodeCategory.OtherSymbol or UnicodeCategory.Control
                or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.Format)
            {
                continue;
            }

            kept.Append(rune.ToString());
        }

        var clean = string.Join(' ', kept.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
        return clean.Length == 0 ? null : clean.Length <= max ? clean : clean[..max].TrimEnd() + "…";
    }
}

/// <summary>Names for the big screen: letters only, first name, at most twenty characters.</summary>
public static class GuestNames
{
    public const string Fallback = "our guest";
    public const string Mystery = "un ospite misterioso";

    public static string? Clean(string? raw)
    {
        var first = (raw ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (first is null || first.Length is < 2 or > 20 || !first.All(c => char.IsLetter(c) || c is '-' or '\''))
        {
            return null;
        }

        return CultureInfo.GetCultureInfo("de-DE").TextInfo.ToTitleCase(first.ToLowerInvariant());
    }
}
