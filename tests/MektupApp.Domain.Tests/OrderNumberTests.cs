using MektupApp.Domain.Letters;

namespace MektupApp.Domain.Tests;

public class OrderNumberTests
{
    [Theory]
    [InlineData("Sedat Yakar", "SY")]
    [InlineData("Şule Çağlar Öztürk", "SO")]   // ilk ve son kelime, Türkçe harfler ASCII
    [InlineData("İsmail", "IS")]                // tek kelime: ilk iki harf
    [InlineData("", "XX")]
    public void Generated_number_is_customer_initials_and_six_digits(string name, string initials)
    {
        var no = OrderNumber.Generate(name);
        Assert.Matches($"^{initials}[1-9][0-9]{{5}}$", no);
    }

    [Fact]
    public void Legacy_number_is_first_8_characters_of_id_uppercase() =>
        Assert.Equal("04F731B2", OrderNumber.Legacy(Guid.Parse("04f731b2-9cfe-40f7-9249-db6b5e3f819a")));

    [Theory]
    [InlineData("#04f731b2", "04F731B2")]
    [InlineData(" #04F7 ", "04F7")]       // "#" ile kısa önek
    [InlineData("04f731", "04F731")]      // "#" olmadan en az 6 karakter
    [InlineData("04F731B2", "04F731B2")]
    [InlineData("SY548640", "SY548640")]
    [InlineData("sy 548 640", "SY548640")]
    [InlineData("#şy54", "SY54")]
    public void Order_number_queries_become_prefixes(string query, string expected) =>
        Assert.Equal(expected, OrderNumber.AsSearchPrefix(query));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Bade")]        // "#" olmadan kısa
    [InlineData("Ankara")]
    [InlineData("Ahmetcan")]    // rakamsız: isim
    [InlineData("#04F")]        // çok kısa
    [InlineData("04F731B2C")]   // çok uzun
    [InlineData("RR123456789TR")]
    public void Other_queries_are_not_order_numbers(string? query) =>
        Assert.Null(OrderNumber.AsSearchPrefix(query));
}
