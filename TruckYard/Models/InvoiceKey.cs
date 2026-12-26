namespace TruckYard.Models;

public static class InvoiceKey
{
    public static bool IsValid(string? key)
    {
        if (key is not { Length: 44 } || !key.All(char.IsAsciiDigit) || key[20..22] != "55")
            return false;

        var sum = 0;
        for (int i = 42; i >= 0; i--)
            sum += (key[i] - '0') * (2 + (42 - i) % 8);
        var remainder = sum % 11;
        return key[43] - '0' == (remainder < 2 ? 0 : 11 - remainder);
    }
}
