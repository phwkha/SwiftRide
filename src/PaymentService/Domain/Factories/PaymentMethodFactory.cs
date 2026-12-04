using PaymentService.Domain.Exceptions;
using SwiftRide.Contracts.Common;

namespace PaymentService.Domain.Factories;

/// <summary>
/// Factory Pattern (Muc 7 PDF): khoi tao bo xu ly theo phuong thuc thanh toan.
/// </summary>
public class PaymentMethodFactory
{
    public IPaymentMethodProcessor Create(string method)
    {
        return PaymentMethods.Normalize(method) switch
        {
            PaymentMethods.Wallet => new WalletPaymentProcessor(),
            PaymentMethods.Momo => new TokenizedGatewayProcessor(PaymentMethods.Momo),
            PaymentMethods.VNPay => new TokenizedGatewayProcessor(PaymentMethods.VNPay),
            PaymentMethods.Stripe => new TokenizedGatewayProcessor(PaymentMethods.Stripe),
            _ => throw new PaymentException(ErrorCodes.ValidationError, 422,
                $"Phuong thuc thanh toan '{method}' khong duoc ho tro.")
        };
    }
}
