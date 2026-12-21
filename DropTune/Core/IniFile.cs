using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DropTune.Core;

/// <summary>
/// Minimal INI editor that keeps the file exactly as it was apart from the keys it changes
/// (order, comments, duplicate keys in other sections, encoding and line endings).
/// </summary>
public sealed class IniFile
{
    private readonly List<string> _lines;
    private readonly Encoding _encoding;
    private readonly string _newline;

    public string FilePath { get; }

    private IniFile(string path, List<string> lines, Encoding encoding, string newline)
    {
        FilePath = path;
        _lines = lines;
        _encoding = encoding;
        _newline = newline;
    }

    public static IniFile Load(string path)
    {
        string text;
        Encoding encoding;
        using (var reader = new StreamReader(path, new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true))
        {
            text = reader.ReadToEnd();
            encoding = reader.CurrentEncoding;
        }
        string newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = new List<string>(text.Split('\n'));
        for (int i = 0; i < lines.Count; i++) lines[i] = lines[i].TrimEnd('\r');
        return new IniFile(path, lines, encoding, newline);
    }

    public void Save() => File.WriteAllText(FilePath, string.Join(_newline, _lines), _encoding);

    public string? Get(string section, string key)
    {
        int i = FindKey(section, key);
        if (i < 0) return null;
        string line = _lines[i];
        return line.Substring(line.IndexOf('=') + 1).Trim();
    }

    public void Set(string section, string key, string value)
    {
        int i = FindKey(section, key);
        if (i >= 0)
        {
            _lines[i] = key + "=" + value;
            return;
        }

        var (start, end) = FindSection(section);
        if (start < 0)
        {
            int insertAt = _lines.Count > 0 && _lines[^1].Length == 0 ? _lines.Count - 1 : _lines.Count;
            _lines.Insert(insertAt, "[" + section + "]");
            _lines.Insert(insertAt + 1, key + "=" + value);
            return;
        }

        // Insert after the last non-blank line of the section.
        int last = start;
        for (int j = start + 1; j < end; j++)
            if (_lines[j].Trim().Length > 0) last = j;
        _lines.Insert(last + 1, key + "=" + value);
    }

    public void Remove(string section, string key)
    {
        int i = FindKey(section, key);
        if (i >= 0) _lines.RemoveAt(i);
    }

    private (int start, int end) FindSection(string section)
    {
        string header = "[" + section + "]";
        for (int i = 0; i < _lines.Count; i++)
        {
            if (!string.Equals(_lines[i].Trim(), header, StringComparison.OrdinalIgnoreCase)) continue;
            int end = i + 1;
            while (end < _lines.Count && !_lines[end].TrimStart().StartsWith("[")) end++;
            return (i, end);
        }
        return (-1, -1);
    }

    private int FindKey(string section, string key)
    {
        var (start, end) = FindSection(section);
        if (start < 0) return -1;
        for (int i = start + 1; i < end; i++)
        {
            string line = _lines[i];
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            if (string.Equals(line.Substring(0, eq).Trim(), key, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }
}
