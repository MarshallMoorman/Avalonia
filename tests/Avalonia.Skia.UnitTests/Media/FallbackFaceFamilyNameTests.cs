#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.UnitTests;
using SkiaSharp;
using Xunit;

namespace Avalonia.Skia.UnitTests.Media
{
    /// <summary>
    /// A face that character fallback finds resolves under the family name it reports, even when the
    /// platform could not match that name before.
    /// </summary>
    /// <remarks>
    /// Android lists each language face of its CJK font collection as an unnamed fallback family, so
    /// a request for the family a face reports in its name table finds nothing, while character
    /// fallback answers with that very face.
    /// </remarks>
    public class FallbackFaceFamilyNameTests
    {
        // The family the CJK test font reports in its name table.
        private const string CjkFamily = "Noto Sans JP";

        // U+4E2D, covered only by the CJK test font.
        private const int CjkCodepoint = 0x4E2D;

        [Theory]
        [InlineData(CjkFamily)]
        [InlineData(null)]
        public void Fallback_Face_Should_Resolve_After_Its_Family_Name_Failed_To_Match(string? fallbackFamily)
        {
            using var platform = new FallbackOnlyFontManagerImpl();

            using (UnitTestApplication.Start(TestServices.MockPlatformRenderInterface.With(fontManagerImpl: platform)))
            {
                var fontManager = FontManager.Current;
                var systemFonts = fontManager.SystemFonts;

                Assert.False(systemFonts.TryGetGlyphTypeface(CjkFamily, FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, out _));

                Assert.True(systemFonts.TryMatchCharacter(CjkCodepoint, FontStyle.Normal, FontWeight.Normal,
                    FontStretch.Normal, fallbackFamily, null, out var typeface));

                Assert.True(fontManager.TryGetGlyphTypeface(typeface, out var glyphTypeface));
                Assert.Equal(CjkFamily, glyphTypeface.FamilyName);
                Assert.True(glyphTypeface.CharacterToGlyphMap.TryGetGlyph(CjkCodepoint, out var glyph));
                Assert.NotEqual(0, glyph);
            }
        }

        /// <summary>
        /// Font manager whose CJK face is reachable through character fallback only, the way Android
        /// lists the faces of its CJK font collection.
        /// </summary>
        private sealed class FallbackOnlyFontManagerImpl : IFontManagerImpl, IDisposable
        {
            private const string DefaultFamily = "Inter";
            private const string Assembly = "?assembly=Avalonia.Skia.UnitTests";

            private SKData? _defaultData;
            private SKData? _cjkData;

            public string GetDefaultFontFamilyName() => DefaultFamily;

            public string[] GetInstalledFontFamilyNames(bool checkForUpdates = false) => new[] { DefaultFamily };

            public bool TryCreateGlyphTypeface(string familyName, FontStyle style, FontWeight weight,
                FontStretch stretch, [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                if (!string.Equals(familyName, DefaultFamily, StringComparison.OrdinalIgnoreCase))
                {
                    platformTypeface = null;

                    return false;
                }

                _defaultData ??= Load("resm:Avalonia.Skia.UnitTests.Assets.Inter-Regular.ttf");

                platformTypeface = new SkiaTypeface(SKTypeface.FromData(_defaultData), FontSimulations.None);

                return true;
            }

            public bool TryMatchCharacter(int codepoint, FontStyle fontStyle, FontWeight fontWeight,
                FontStretch fontStretch, string? familyName, CultureInfo? culture,
                [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                _cjkData ??= Load("resm:Avalonia.Skia.UnitTests.Fonts.NotoSansJP-Subset.ttf");

                var skTypeface = SKTypeface.FromData(_cjkData);

                if (!skTypeface.ContainsGlyph(codepoint))
                {
                    skTypeface.Dispose();

                    platformTypeface = null;

                    return false;
                }

                platformTypeface = new SkiaTypeface(skTypeface, FontSimulations.None);

                return true;
            }

            public bool TryCreateGlyphTypeface(Stream stream, FontSimulations fontSimulations,
                [NotNullWhen(true)] out IPlatformTypeface? platformTypeface)
            {
                var skTypeface = SKTypeface.FromStream(stream);

                platformTypeface = skTypeface is null ? null : new SkiaTypeface(skTypeface, fontSimulations);

                return platformTypeface is not null;
            }

            public bool TryGetFamilyTypefaces(string familyName,
                [NotNullWhen(true)] out System.Collections.Generic.IReadOnlyList<Typeface>? familyTypefaces)
            {
                familyTypefaces = null;

                return false;
            }

            public void Dispose()
            {
                _defaultData?.Dispose();
                _cjkData?.Dispose();
            }

            private static SKData Load(string uri)
            {
                var assetLoader = AvaloniaLocator.Current.GetRequiredService<IAssetLoader>();

                using var stream = assetLoader.Open(new Uri(uri + Assembly, UriKind.Absolute));

                return SKData.Create(stream);
            }
        }
    }
}
