using PdfSharp.Drawing;

namespace SunatBilling.Infrastructure.Pdf;

// A piece of a layout that is never split, drawn from its top coordinate
internal sealed record Block(double Height, Action<XGraphics, double> Draw)
{
    public static Block Space(double height) => new(height, (_, _) => { });

    public static Block Stack(IReadOnlyList<Block> blocks) => new(blocks.Sum(b => b.Height), (graphics, y) =>
    {
        foreach (var block in blocks)
        {
            block.Draw(graphics, y);
            y += block.Height;
        }
    });
}
