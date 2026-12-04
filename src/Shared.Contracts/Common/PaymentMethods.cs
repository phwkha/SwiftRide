namespace SwiftRide.Contracts.Common;

public static class PaymentMethods
{
    public const string Wallet = "Wallet";
    public const string Momo = "Momo";
    public const string VNPay = "VNPay";
    public const string Stripe = "Stripe";

    private static readonly string[] All = [Wallet, Momo, VNPay, Stripe];

    public static string? Normalize(string? method)
        => All.FirstOrDefault(value => string.Equals(value, method, StringComparison.OrdinalIgnoreCase));
}
