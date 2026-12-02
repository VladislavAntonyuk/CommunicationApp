using Android.App;
using Android.Content;
using Android.Content.PM;

namespace CommunicationClient;

[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter([Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataScheme = "com.companyname.communicationclient")]
public class WebAuthenticationCallbackActivity : WebAuthenticatorCallbackActivity;
