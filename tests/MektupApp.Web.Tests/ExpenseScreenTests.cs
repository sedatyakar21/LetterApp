using MektupApp.Application.Admin;
using MektupApp.Application.Expenses;
using MektupApp.Web.Areas.Admin.Controllers;

namespace MektupApp.Web.Tests;

public class ExpenseScreenTests
{
    [Theory]
    [InlineData("1.250,50", 1250.50)]
    [InlineData("1250,5", 1250.5)]
    [InlineData("1250.50", 1250.50)]
    [InlineData("1250.5", 1250.5)]
    [InlineData("1.250", 1250)]
    [InlineData("1.250.000", 1250000)]
    [InlineData(" 99 ₺ ", 99)]
    [InlineData("75 TL", 75)]
    public void Amount_accepts_turkish_and_dot_decimal_input(string text, decimal expected) =>
        Assert.Equal(expected, ExpensesController.ParseAmount(text));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("12,5,0")]
    [InlineData("-10")]
    public void Invalid_amount_text_is_not_parsed(string text) => Assert.Null(ExpensesController.ParseAmount(text));

    private static ExpenseDto Row(string category, decimal gross, decimal vat) => new(
        Guid.NewGuid(), new DateOnly(2026, 12, 1), Guid.NewGuid(), category, "x", gross, 0.20m, vat,
        null, null, null, null, null, DateTime.UtcNow, "admin", null, null);

    [Fact]
    public void Expense_totals_are_grouped_by_category_largest_first()
    {
        var list = new ExpenseListDto(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31), null,
            [Row("Zarf", 120, 20), Row("Kira", 1200, 200), Row("Zarf", 60, 10)]);

        Assert.Equal(new AmountTotals(1150, 230, 1380), list.Totals);
        Assert.Equal(["Kira", "Zarf"], list.ByCategory.Select(c => c.CategoryName));
        Assert.Equal(2, list.ByCategory[1].Count);
        Assert.Equal(180, list.ByCategory[1].Totals.Gross);
    }

    [Fact]
    public void Profit_excludes_test_payments_and_subtracts_expenses()
    {
        DeliveredOrderRowDto Order(decimal collected, decimal vat, bool test) =>
            new(Guid.NewGuid(), "1", "A", "B", DateTime.UtcNow, null, collected, 0, vat, 0.20m, test);
        var orders = new DeliveredOrdersReportDto(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31),
            [Order(600, 100, false), Order(240, 40, false), Order(999, 166.5m, true)]);

        var vm = new ReportsViewModel(orders, new AmountTotals(1000, 150, 1150));

        Assert.Equal(new AmountTotals(700, 140, 840), vm.Revenue);
        Assert.Equal(new AmountTotals(-300, -10, -310), vm.Profit);
    }
}
