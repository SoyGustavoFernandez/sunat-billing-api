using System.Text;

namespace SunatBilling.Infrastructure.Pdf;

// Fills lines of a fixed width with words
internal sealed class LineBuffer(double width, Func<char, double> measure)
{
    private readonly StringBuilder _line = new();
    private double _used;

    public List<string> Lines { get; } = [];

    public void Add(string word)
    {
        var size = word.Sum(measure);
        var space = _line.Length == 0 ? 0 : measure(' ');
        if (_used + space + size <= width)
        {
            _line.Append(space > 0 ? " " : string.Empty).Append(word);
            _used += space + size;
            return;
        }

        if (_line.Length > 0)
        {
            Close();
        }

        foreach (var c in word)
        {
            Append(c);
        }
    }

    public void Close()
    {
        Lines.Add(_line.ToString());
        _line.Clear();
        _used = 0;
    }

    private void Append(char c)
    {
        var size = measure(c);
        if (_line.Length > 0 && _used + size > width)
        {
            Close();
        }

        _line.Append(c);
        _used += size;
    }
}
