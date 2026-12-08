using System.Text;
using MektupApp.Application.Letters;

namespace MektupApp.Web.Tests;

public class DocumentSignatureTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46];

    [Theory]
    [InlineData(".pdf")]
    [InlineData(".PDF")]
    public void Real_pdf_is_accepted(string ext) => Assert.True(DocumentSignature.Matches(Pdf, ext));

    [Fact]
    public void Pdf_header_may_follow_leading_bytes() =>
        Assert.True(DocumentSignature.Matches([.. new byte[] { 0xEF, 0xBB, 0xBF }, .. Pdf], ".pdf"));

    [Fact]
    public void Images_are_accepted_by_signature()
    {
        Assert.True(DocumentSignature.Matches(Png, ".png"));
        Assert.True(DocumentSignature.Matches(Jpeg, ".jpg"));
        Assert.True(DocumentSignature.Matches(Jpeg, ".jpeg"));
    }

    [Fact]
    public void Renamed_or_unknown_files_are_rejected()
    {
        Assert.False(DocumentSignature.Matches(Encoding.ASCII.GetBytes("<html><script>"), ".pdf")); // HTML'in adı .pdf yapılmış
        Assert.False(DocumentSignature.Matches(Encoding.ASCII.GetBytes("MZ\x90\0"), ".pdf"));       // exe
        Assert.False(DocumentSignature.Matches(Pdf, ".png"));                                       // uzantı uyuşmuyor
        Assert.False(DocumentSignature.Matches(Jpeg, ".png"));
        Assert.False(DocumentSignature.Matches(Png, ".docx"));                                      // izin verilmeyen tür
        Assert.False(DocumentSignature.Matches([], ".pdf"));
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\" encoding=\"UTF-8\"?><Invoice xmlns=\"urn:oasis\"></Invoice>", ".xml")]
    [InlineData("﻿\r\n  <Invoice><ID>BMK1</ID></Invoice>", ".xml")]
    [InlineData("<!DOCTYPE html><html><body><table></table></body></html>", ".html")]
    [InlineData("<HTML><HEAD><meta charset=\"windows-1254\"></HEAD><BODY>e-Arşiv</BODY></HTML>", ".htm")]
    public void Invoice_markup_is_accepted(string text, string ext) =>
        Assert.True(DocumentSignature.MatchesMarkup(Encoding.UTF8.GetBytes(text), ext));

    [Fact]
    public void Invoice_markup_rejects_binary_or_wrong_content()
    {
        Assert.False(DocumentSignature.MatchesMarkup(Pdf, ".xml"));                                            // PDF'in adı .xml
        Assert.False(DocumentSignature.MatchesMarkup(Png, ".html"));                                           // ikili dosya
        Assert.False(DocumentSignature.MatchesMarkup(Encoding.ASCII.GetBytes("merhaba"), ".html"));            // düz metin
        Assert.False(DocumentSignature.MatchesMarkup(Encoding.ASCII.GetBytes("<?xml version=\"1.0\"?>"), ".html"));
        Assert.False(DocumentSignature.MatchesMarkup(Encoding.ASCII.GetBytes("<html></html>"), ".pdf"));       // başka uzantı
        Assert.False(DocumentSignature.MatchesMarkup([], ".xml"));
        // Müşteri belgelerinde HTML / XML hâlâ kabul edilmez.
        Assert.False(DocumentSignature.Matches(Encoding.ASCII.GetBytes("<html></html>"), ".html"));
    }
}
