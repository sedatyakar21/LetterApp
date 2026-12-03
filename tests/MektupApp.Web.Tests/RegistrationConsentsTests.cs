using MektupApp.Web.Infrastructure;

namespace MektupApp.Web.Tests;

public class RegistrationConsentsTests
{
    [Fact]
    public void Reports_each_unchecked_box()
    {
        Assert.Equal(["AcceptTerms", "AcceptPrivacyPolicy"],
            RegistrationConsents.Missing(false, false).Select(m => m.Field));
        Assert.Equal("AcceptTerms", Assert.Single(RegistrationConsents.Missing(false, true)).Field);
        Assert.Equal("AcceptPrivacyPolicy", Assert.Single(RegistrationConsents.Missing(true, false)).Field);
        Assert.Empty(RegistrationConsents.Missing(true, true));
    }
}
