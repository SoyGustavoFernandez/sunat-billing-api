namespace SunatBilling.Application.Abstractions;

public interface ICdrParser
{
    CdrResult Parse(byte[] cdrZip);
}
