using System;
using System.IO;
using System.Collections;
using System.Reflection;
using UnityEngine;
using BytePop;
using BytePop.AGS.Access.Authentication;
using BytePop.Tests;
// Run in Play mode at signed-out Login: unity command "script run" --file Tools/VerifyUpgradeForm.cs
// The account form runs against an isolated fake login and fake account wrapper: no live email or upgrade request.
public static class VerifyUpgradeForm
{
 static int checks;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
 public static string Main(){var c=UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();if(!Application.isPlaying||c==null||c.CurrentScreen!=AppScreen.Login||c.loginController.State!=AuthenticationState.SignedOut)throw new Exception("Start at signed-out Login.");c.StartCoroutine(Guard(Run(c)));return "Testing combined upgrade form with isolated authentication and account wrappers.";}
 static IEnumerator Guard(IEnumerator run){while(true){bool more;try{more=run.MoveNext();}catch(Exception e){File.WriteAllText("Local/Verification/upgrade-form-results.txt","FAILED: "+e);yield break;}if(!more)break;yield return run.Current;}}
 static void Call(ApplicationFlow c,string method)=>typeof(ApplicationFlow).GetMethod(method,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(c,null);
 static IEnumerator Run(ApplicationFlow c)
 {
  checks=0;var actual=c.account.accounts;var save=new LocalSave();string before=File.Exists(save.Path)?File.ReadAllText(save.Path):null;
  var root=new GameObject("Isolated upgrade form verification");var fake=root.AddComponent<LoginController>();fake.client=root.AddComponent<AuthenticationTests.FakeClient>();var auth=root.AddComponent<AuthenticationTests.FakeAuth>();fake.auth=auth;fake.lobby=root.AddComponent<AuthenticationTests.FakeLobby>();fake.profile=root.AddComponent<AuthenticationTests.FakeProfile>();var api=root.AddComponent<AccountUpgradeTests.FakeAccounts>();api.Requirements=AccountRequirementTests.ExampleRules();
  try
  {
   c.session.Initialize(new LocalSave(Path.Combine(Application.temporaryCachePath,"upgrade-ui-"+Guid.NewGuid()+".json")),42);c.account.accounts=api;
   // The fake login is signed in but not connected to ApplicationFlow, so no AGS services start; AccountController uses it directly.
   fake.Initialize();fake.Login();auth.login(true);c.account.Configure(fake);c.login.gameObject.SetActive(false);Call(c,"AdmitGameplay");yield return null;
   Call(c,"ShowLinkAccount");c.modals.linkAccount.upgrade.button.onClick.Invoke();var f=c.modals.upgrade;
   Check(f.code.input.characterLimit==0&&f.code.input.keyboardType==TouchScreenKeyboardType.Default,"Code input accepts unrestricted text length with normal keyboard");Check(f.code.input.onValidateInput("",0,'A')=='A'&&f.code.input.onValidateInput("",0,'!')=='!'&&f.code.input.onValidateInput("",0,' ')=='\0'&&f.code.input.onValidateInput("",0,'\t')=='\0',"Code input filters whitespace only");
   f.username.input.text="BytePopPlayer";f.email.input.text="player@example.com";f.password.input.text=f.confirmation.input.text="Test-Password1";
   f.password.input.text=f.confirmation.input.text="abc";f.submit.button.onClick.Invoke();Check(c.account.ErrorField==AccountField.Password&&f.status.label.text.Contains("8")&&api.upgrades==0,"Short password identifies the field and configured minimum before submitting");Check(f.password.hint.text.Contains("8–32")&&f.username.hint.text.Contains("3–48"),"Actual rule hints displayed beside inputs");yield return new WaitForSecondsRealtime(.2f);ScreenCapture.CaptureScreenshot(Path.GetFullPath("Local/Verification/upgrade-requirements-error.png"));yield return new WaitForSecondsRealtime(.1f);f.password.input.text=f.confirmation.input.text="Test-Password1";
   f.sendCode.button.onClick.Invoke();f.sendCode.button.onClick.Invoke();Check(api.sends==1,"Duplicate Send Code submits once");Check(c.modals.Active==f,"Sending code stays on form");Check(f.sendCode.button.interactable==false&&f.submit.button.interactable==false,"Busy form disables both actions");
   api.sent(AccountActionResult.Fail("Could not send code. Please retry."));Check(c.modals.Active==f&&f.status.label.text.Contains("retry"),"Send error shown on same page");Check(f.password.Value=="Test-Password1","Send error preserves password");
   f.sendCode.button.onClick.Invoke();api.sent(AccountActionResult.Ok());Check(c.modals.Active==f&&f.status.label.text.Contains("Code sent"),"Code success shown inline");Check(c.account.MessageIsError==false,"Success notice is not an error");
   f.code.input.text="AbC-12_XyZ!";f.submit.button.onClick.Invoke();f.submit.button.onClick.Invoke();Check(api.upgrades==1,"Duplicate upgrade submits once");api.upgraded(AccountActionResult.Fail("Invalid or expired code. Send a new code and try again."));yield return null;
   Check(c.modals.Active==f,"Failed upgrade stays on form");Check(f.code.Value=="AbC-12_XyZ!"&&f.username.Value=="BytePopPlayer"&&f.password.Value=="Test-Password1","Upgrade failure retains current fields");Check(f.status.label.text.Contains("expired"),"Upgrade error visible inline");
   BytePop.Editor.BytePopPreview.Phone();yield return new WaitForSecondsRealtime(.2f);ScreenCapture.CaptureScreenshot(Path.GetFullPath("Local/Verification/upgrade-combined-error.png"));yield return new WaitForSecondsRealtime(.1f);
   f.username.input.text="CorrectedPlayer";f.password.input.text=f.confirmation.input.text="Corrected-Password1";f.code.input.text="Retry_Code-ABC";f.submit.button.onClick.Invoke();Check(api.submittedName=="CorrectedPlayer"&&api.submittedPassword=="Corrected-Password1"&&api.submittedCode=="Retry_Code-ABC","Retry uses edited fields");
   api.upgraded(AccountActionResult.Fail("Try again"));f.SendMessage("OnApplicationPause",true);Check(f.password.Value==""&&f.confirmation.Value==""&&f.code.Value=="","Pause clears passwords and code");Check(c.modals.Active==f,"Pause does not navigate to another form");
   f.password.input.text=f.confirmation.input.text="Corrected-Password1";f.code.input.text="Retry_Code-ABC";f.submit.button.onClick.Invoke();api.upgraded(AccountActionResult.Ok());Check(c.modals.Active==c.modals.linkAccount,"Success returns to Link Account");Check(auth.PlayerId=="test-player","Upgrade preserves player ID");Check(f.password.Value==""&&f.code.Value=="","Leaving form clears secrets");
   Check((File.Exists(save.Path)?File.ReadAllText(save.Path):null)==before,"Existing user save unchanged");
   File.WriteAllText("Local/Verification/upgrade-form-results.txt","PASSED: "+checks+" combined form checks. Fake SDK only; no live email or upgrade request.");
  }
  finally{c.account.accounts=actual;c.account.Configure(c.loginController);c.session.Initialize();Call(c,"ShowLogin");UnityEngine.Object.Destroy(root);}
 }
}
