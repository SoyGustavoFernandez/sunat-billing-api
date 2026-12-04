namespace SunatBilling.Application.Abstractions;

public interface IZipPackager
{
    byte[] Pack(string xmlFileName, byte[] xmlContent);

    // Enforces entry count and size limits
    byte[] UnpackSingleXml(byte[] zipContent);
}
