using MektupApp.Web.Infrastructure;

namespace MektupApp.Web.Tests;

public class RegistrationConsentsTests
{
    [Fact]
    public void All_three_boxes_are_required() =>
        Assert.Equal(["AcceptTerms", "AcceptPrivacyNotice", "AcceptPrivacyPolicy"],
            RegistrationConsents.Missing(false, false, false).Select(m => m.Field));

    [Fact]
    public void Each_box_is_checked_separately()
    {
        Assert.Equal("AcceptPrivacyNotice", Assert.Single(RegistrationConsents.Missing(true, false, true)).Field);
        Assert.Equal("AcceptPrivacyPolicy", Assert.Single(RegistrationConsents.Missing(true, true, false)).Field);
        Assert.Empty(RegistrationConsents.Missing(true, true, true));
    }
}
