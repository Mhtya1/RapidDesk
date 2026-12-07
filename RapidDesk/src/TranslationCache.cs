using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace RapidDesk {
    // UI-thread-only, bounded session cache. Text and credentials never go to disk.
    internal sealed class TranslationCache {
        private sealed class Entry { internal string Key, Text; }
        private readonly Dictionary<string, LinkedListNode<Entry>> entries = new Dictionary<string, LinkedListNode<Entry>>();
        private readonly LinkedList<Entry> recent = new LinkedList<Entry>();
        private readonly int capacity, characterLimit;
        private int characters;
        private string copiedInput, copiedOutput, copiedContext;
        private uint copiedSequence;
        private bool ownsClipboard;
        internal TranslationCache(int capacity = 128, int characterLimit = 2000000) { this.capacity = capacity; this.characterLimit = characterLimit; }
        internal static string Normalize(string text) { return text.Replace("\r\n", "\n").Replace('\r', '\n'); }
        private static string Hash(string value) {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(value)));
        }
        internal static string Context(Settings settings, bool toChinese) {
            return Hash(Paths.Json().Serialize(new string[] { settings.Provider, Translator.Endpoint(settings.BaseUrl).AbsoluteUri,
                settings.Model.Trim(), settings.ForeignLanguage, toChinese.ToString(), settings.GetKey() }));
        }
        internal static string Key(string text, string context) { return Hash(context + "\n" + Normalize(text)); }
        internal void RememberClipboardResult(string input, string output, string context) {
            copiedInput = input; copiedOutput = output; copiedContext = context; ownsClipboard = false;
        }
        internal void MarkClipboardCopied(uint sequence) { copiedSequence = sequence; ownsClipboard = true; }
        internal string ResolveClipboardInput(string text, uint sequence, string context) {
            return ownsClipboard && copiedSequence == sequence && context == copiedContext &&
                Normalize(text) == Normalize(copiedOutput) ? copiedInput : text;
        }
        internal bool TryGetClipboard(string text, uint sequence, string context, out string result) {
            return TryGet(Key(ResolveClipboardInput(text, sequence, context), context), out result);
        }
        internal bool TryGetOwnedClipboard(uint sequence, string context, out string result) {
            result = null;
            return ownsClipboard && sequence == copiedSequence && context == copiedContext &&
                TryGet(Key(copiedInput, context), out result);
        }
        internal bool TryGet(string key, out string text) {
            LinkedListNode<Entry> node;
            if (!entries.TryGetValue(key, out node)) { text = null; return false; }
            recent.Remove(node); recent.AddFirst(node); text = node.Value.Text; return true;
        }
        internal void Store(string key, string text) {
            if (String.IsNullOrWhiteSpace(text) || text.Length > characterLimit) return;
            LinkedListNode<Entry> existing;
            if (entries.TryGetValue(key, out existing)) Remove(existing);
            var node = recent.AddFirst(new Entry { Key = key, Text = text }); entries.Add(key, node); characters += text.Length;
            while (entries.Count > capacity || characters > characterLimit) Remove(recent.Last);
        }
        private void Remove(LinkedListNode<Entry> node) { entries.Remove(node.Value.Key); characters -= node.Value.Text.Length; recent.Remove(node); }
    }
}
