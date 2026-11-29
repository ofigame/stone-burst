using KatKat.Game;
using NUnit.Framework;

namespace KatKat.Tests
{
    /// <summary>Açılışta güncelleme denetimi (2026-11-29): sürüm karşılaştırma ve App Store yanıtı.</summary>
    public class AppUpdateTests
    {
        [Test]
        public void IsNewer_ComparesNumericParts()
        {
            Assert.IsTrue(AppUpdate.IsNewer("1.0.26", "1.0.25"));
            Assert.IsTrue(AppUpdate.IsNewer("1.0.100", "1.0.99"));
            Assert.IsTrue(AppUpdate.IsNewer("1.1", "1.0.30"));
            Assert.IsTrue(AppUpdate.IsNewer("1.0.1", "1.0"));
            Assert.IsFalse(AppUpdate.IsNewer("1.0.25", "1.0.25"));
            Assert.IsFalse(AppUpdate.IsNewer("1.0", "1.0.0"));
            Assert.IsFalse(AppUpdate.IsNewer("1.0.9", "1.0.10"));
            Assert.IsFalse(AppUpdate.IsNewer("", "1.0"));
        }

        [Test]
        public void ParseLookup_ReadsVersionAndUrl()
        {
            const string json = "{\"resultCount\":1,\"results\":[{\"trackId\":123,\"version\":\"1.0.26\",\"trackViewUrl\":\"https:\\/\\/apps.apple.com\\/tr\\/app\\/stone-burst\\/id123?uo=4\"}]}";
            Assert.IsTrue(AppUpdate.ParseLookup(json, out var v, out var u));
            Assert.AreEqual("1.0.26", v);
            Assert.AreEqual("https://apps.apple.com/tr/app/stone-burst/id123?uo=4", u);
            Assert.IsFalse(AppUpdate.ParseLookup("{\"resultCount\":0,\"results\":[]}", out _, out _));
        }
    }
}
