namespace Dawi.ViewModels;

public sealed class FinanceSummary
{
    public decimal Sales { get; set; }
    public decimal Platform { get; set; }
    public decimal Pharmacy { get; set; }
    public decimal Sellers { get; set; }
    public decimal Shipping { get; set; }
    public int Paid { get; set; }
    public int Unpaid { get; set; }
    public decimal Subsidies { get; set; }
    public decimal Balance => Platform - Subsidies;
}
