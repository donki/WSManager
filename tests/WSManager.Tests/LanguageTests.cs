using System.Globalization;
using System.Text.RegularExpressions;
using SocWsManager.Localization;
using SocWsManager.Services;

namespace SocWsManager.Tests;

/// <summary>Los cinco idiomas (General §7): tablas completas, detección del idioma de Windows y novedades.</summary>
public sealed class LanguageTests
{
    public static TheoryData<string> All => [.. Loc.Languages];

    private static string Holes(string text) =>
        string.Join(",", Regex.Matches(text, @"\{\d+[^}]*\}").Select(m => m.Value).Distinct().Order());

    [Fact]
    public void Son_los_cinco_y_en_su_orden() => Assert.Equal(["es", "en", "fr", "it", "pt-BR"], Loc.Languages);

    [Theory]
    [MemberData(nameof(All))]
    public void Cada_tabla_tiene_todas_las_claves_con_los_mismos_huecos(string language)
    {
        var table = Loc.Table(language);
        Assert.Equal(Loc.EnglishTable.Keys.Order(), table.Keys.Order());
        foreach (var (key, en) in Loc.EnglishTable)
        {
            Assert.False(string.IsNullOrWhiteSpace(table[key]), $"{language}:{key} vacío");
            Assert.True(Holes(en) == Holes(table[key]), $"{language}:{key}: huecos distintos");
            Assert.True(en.Count(c => c == '\n') == table[key].Count(c => c == '\n'), $"{language}:{key}: saltos de línea distintos");
        }
    }

    [Fact]
    public void Las_tablas_nuevas_no_son_copias_de_la_inglesa()
    {
        foreach (var language in Loc.Languages.Where(l => l != "en"))
        {
            var table = Loc.Table(language);
            var same = Loc.EnglishTable.Count(p => p.Value.Length > 30 && table[p.Key] == p.Value);
            Assert.True(same == 0, $"{language}: {same} textos largos en inglés");
        }
    }

    [Fact]
    public void El_frances_lleva_espacio_duro_antes_de_los_signos_dobles()
    {
        foreach (var (key, text) in Loc.Table("fr"))
            if (key != "ErrAffixChars")   // ahí los signos son la lista de caracteres prohibidos
                Assert.False(Regex.IsMatch(text, @" [;?!»]| :(\s|$)|« "), key);
    }

    [Theory]
    [InlineData("es-MX", "es")]
    [InlineData("en-GB", "en")]
    [InlineData("fr-CA", "fr")]
    [InlineData("it-CH", "it")]
    [InlineData("pt", "pt-BR")]
    [InlineData("pt-PT", "pt-BR")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("de-DE", "en")]
    [InlineData("", "en")]
    [InlineData(null, "en")]
    public void Detecta_el_idioma_de_Windows(string? culture, string expected)
    {
        Assert.Equal(expected, Loc.Match(culture));
        if (culture is null)
            return;
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            Assert.Equal(expected, Loc.SystemLanguage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Fact]
    public void Solo_valen_los_codigos_de_los_cinco()
    {
        Assert.All(Loc.Languages, l => Assert.True(Loc.IsSupported(l)));
        Assert.All(new[] { null, "", "pt", "de", "ES" }, l => Assert.False(Loc.IsSupported(l)));
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Las_novedades_que_se_ensenan_estan_en_cada_idioma(string language)
    {
        var mine = WhatsNew.Load(language);
        var english = WhatsNew.Load("en");
        Assert.Equal(english.Count, mine.Count);
        for (var i = 0; i < mine.Count; i++)
        {
            Assert.Equal(english[i].Items.Count, mine[i].Items.Count);
            if (language != "en")
                Assert.Empty(mine[i].Items.Intersect(english[i].Items));
        }
    }
}
