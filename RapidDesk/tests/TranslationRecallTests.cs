using System;
using RapidDesk;

// Exercises the live cache/clipboard resolver without Forms, input or API calls.
internal static class TranslationRecallTests {
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    public static int Main() {
        try {
            var cache = new TranslationCache();
            var settings = new Settings(); settings.SetKey("fictional-test-key");
            string context = TranslationCache.Context(settings, true);
            string source = "Hello\r\nworld", result = "你好\n世界", found;
            Check(!cache.TryGetClipboard(source, 9, context, out found), "No preview before a successful translation");
            cache.Store(TranslationCache.Key(source, context), result);
            cache.RememberClipboardResult(source, result, context);
            cache.MarkClipboardCopied(10);
            Check(cache.TryGetOwnedClipboard(10, context, out found) && found == result, "Immediate preview without any OLE clipboard call");
            Check(!cache.TryGetOwnedClipboard(11, context, out found), "Clipboard sequence change invalidates instant preview");
            for (int i = 0; i < 50; i++)
                Check(cache.TryGetClipboard(result, 10, context, out found) && found == result, "Repeated reopen must resolve copied output to cached original");
            Check(cache.TryGetClipboard("Hello\nworld", 11, context, out found) && found == result, "Reselecting identical source must hit cache");
            Check(!cache.TryGetClipboard("New selection", 12, context, out found), "New selection must not reuse old result");
            Check(cache.ResolveClipboardInput(result, 12, context) == result, "Explicitly copied translation is new input");
            Check(!cache.TryGetClipboard(result, 10, TranslationCache.Context(settings, false), out found), "Opposite direction must not show stale result");
            settings.ForeignLanguage = "日本語";
            Check(!cache.TryGetClipboard(result, 10, TranslationCache.Context(settings, true), out found), "Changed language invalidates preview");
            settings.ForeignLanguage = "English"; settings.Model = "other-model";
            Check(!cache.TryGetClipboard(result, 10, TranslationCache.Context(settings, true), out found), "Changed model invalidates preview");
            cache.Store(TranslationCache.Key(source, context), "");
            Check(cache.TryGetClipboard(result, 10, context, out found) && found == result, "Failed/empty result must not erase completed translation");
            Console.WriteLine("PASS: immediate cached reopen, repeated reopen, same selection, new selection, clipboard ownership, direction/language/model isolation, successful-result preservation. No UI or network.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
