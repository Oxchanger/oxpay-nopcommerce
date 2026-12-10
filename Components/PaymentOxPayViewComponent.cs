using Microsoft.AspNetCore.Mvc;
using Nop.Web.Framework.Components;

namespace Nop.Plugin.Payments.OxPay.Components
{
    [ViewComponent(Name = "PaymentOxPay")]
    public class PaymentOxPayViewComponent : NopViewComponent
    {
        public IViewComponentResult Invoke()
        {
            return View("~/Plugins/Payments.OxPay/Views/PaymentInfo.cshtml");
        }
    }
}
