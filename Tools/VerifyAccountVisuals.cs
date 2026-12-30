using System;
using System.Collections;
using UnityEngine.UI;
using System.IO;
using System.Reflection;
using UnityEngine;
using BytePop;
using BytePop.AGS.Access.Authentication;
public static class VerifyAccountVisuals
{
 static int checks;
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;}
 static void Inside(RectTransform child,RectTransform parent,string name)
 {
  var corners=new Vector3[4];child.GetWorldCorners(corners);var bounds=parent.rect;bounds.xMin-=1;bounds.xMax+=1;bounds.yMin-=1;bounds.yMax+=1;
  foreach(var corner in corners)Check(bounds.Contains((Vector2)parent.InverseTransformPoint(corner)),name+" exceeds "+parent.name);
 }
 public static string Main()
 {
  var c=UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();if(!Application.isPlaying||c==null||c.CurrentScreen!=AppScreen.Login||c.loginController.State!=AuthenticationState.SignedOut)throw new Exception("Start at signed-out Login.");
  c.StartCoroutine(Guard(Run(c)));return "Started isolated account visual verification. No SDK requests or save writes.";
 }
 static IEnumerator Guard(IEnumerator run)
 {
  while(true){bool more;try{more=run.MoveNext();}catch(Exception e){File.WriteAllText("Local/Verification/account-visual-results.txt","FAILED after "+checks+" checks: "+e);yield break;}if(!more)break;yield return run.Current;}
 }
 static IEnumerator Run(ApplicationFlow c)
 {
  var layout=c.GetComponentInChildren<PortraitLayout>(true);checks=0;
  var stages=new[]{"login-android","login-ios","ags","profile","how","link-android","link-ios","upgrade","connecting","ags-error","link-error"};
  foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(390,844),new Vector2Int(430,932)})
  {
   BytePop.Editor.BytePopPreview.SetSize(size.x,size.y);yield return new WaitForSecondsRealtime(.2f);
   layout.previewSafeArea=new Rect(0,34,size.x,size.y-78);layout.Apply();
   foreach(string stage in stages)
   {
    foreach(var k in c.GetComponentsInChildren<KeyboardAwareForm>(true))k.previewKeyboardPixels=0;
    ShowStage(stage);yield return new WaitForSecondsRealtime(.1f);Canvas.ForceUpdateCanvases();yield return null;
    if(stage.StartsWith("login")||stage=="connecting")
    {
     Inside((RectTransform)c.login.menu.transform,layout.safeArea,stage);
     Check(Mathf.Abs(c.login.hero.rectTransform.TransformPoint(c.login.hero.rectTransform.rect.center).x-((RectTransform)c.login.menu.transform).TransformPoint(((RectTransform)c.login.menu.transform).rect.center).x)<1,"Phone icon is not centered");
     foreach(var b in new[]{c.login.ags,c.login.google,c.login.apple}){var i=b.GetComponent<Image>();Check(i.sprite&&i.color.a>.99f,"Missing login action background");}
    }
    if(c.modals.Active)Inside((RectTransform)c.modals.Active.transform,layout.safeArea,stage);
    if(stage=="upgrade"){var f=c.modals.upgrade;var ir=(RectTransform)f.code.input.transform;var br=(RectTransform)f.sendCode.transform;Check(Mathf.Abs(ir.TransformPoint(ir.rect.center).y-br.TransformPoint(br.rect.center).y)<1,"Code and Send Code are not horizontally aligned");Check(ir.TransformPoint(ir.rect.max).x<br.TransformPoint(br.rect.min).x,"Code overlaps Send Code");}
    foreach(var field in c.GetComponentsInChildren<TextInputView>())
    {
     var scroll=field.GetComponentInParent<ScrollRect>();if(scroll){if(scroll.content.rect.height<=scroll.viewport.rect.height+1)Inside((RectTransform)field.input.transform,scroll.viewport,"Input "+field.name);else{var edges=new Vector3[4];field.input.GetComponent<RectTransform>().GetWorldCorners(edges);foreach(var e in edges){var x=scroll.viewport.InverseTransformPoint(e).x;Check(x>=scroll.viewport.rect.xMin+0.5f&&x<=scroll.viewport.rect.xMax-.5f,"Input sides clipped by viewport");}}}
    }
    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Local/Verification/account-fixed-"+size.x+"-"+stage+".png"));yield return new WaitForSecondsRealtime(.07f);
   }
   foreach(var stage in new[]{"ags","upgrade"})
   {
    ShowStage(stage);yield return null;var k=c.GetComponentInChildren<KeyboardAwareForm>();k.previewKeyboardPixels=size.y<600?230:320;if(stage=="upgrade"){c.modals.upgrade.code.input.Select();c.modals.upgrade.code.input.ActivateInputField();}
    yield return new WaitForSecondsRealtime(.1f);Canvas.ForceUpdateCanvases();yield return null;
    var world=new Vector3[4];k.popup.GetWorldCorners(world);foreach(var corner in world){var screen=RectTransformUtility.WorldToScreenPoint(null,corner);Check(screen.y>=k.previewKeyboardPixels-1&&screen.y<=size.y-43,"Form overlaps keyboard or safe area");}
    Check(k.scroll.viewport.rect.height>=75,"Form viewport collapsed");if(stage=="upgrade"){Check(k.scroll.content.rect.height>k.scroll.viewport.rect.height,"Upgrade must scroll above keyboard");Check(Vector2.Distance(RectTransformUtility.WorldToScreenPoint(null,world[0]),RectTransformUtility.WorldToScreenPoint(null,world[3]))>size.x*.65f,"Keyboard form shrank too narrow");}
    if(stage=="upgrade")
    {
     Inside((RectTransform)c.modals.upgrade.submit.transform,k.popup,"Upgrade footer");
     Inside((RectTransform)c.modals.upgrade.back.transform,k.popup,"Back action");
    }
    ScreenCapture.CaptureScreenshot(Path.GetFullPath("Local/Verification/account-fixed-"+size.x+"-"+stage+"-keyboard.png"));yield return new WaitForSecondsRealtime(.07f);
    k.previewKeyboardPixels=0;UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
   }
  }
  Check(c.modals.howToPlay.back.label.fontSize==14&&c.modals.linkAccount.back.label.fontSize==14&&c.modals.upgrade.back.label.fontSize==14&&c.login.emailForm.back.label.fontSize==14,"Inconsistent Back typography");
  layout.previewSafeArea=null;BytePop.Editor.BytePopPreview.Phone();ShowStage("login");layout.Apply();
  File.WriteAllText("Local/Verification/account-visual-results.txt","PASSED: "+checks+" geometry/style checks; 11 account UI states at 320x568, 390x844, 430x932 with top44/bottom34 insets; two keyboard form previews per size. Visual fixtures only: no SDK requests or save writes.");
 }
 static void Set(object o,string name,object value){var p=o.GetType().GetProperty(name,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);if(p!=null)p.SetValue(o,value);else o.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(o,value);}
 static string ShowStage(string stage)
 {
  var c=UnityEngine.Object.FindAnyObjectByType<ApplicationFlow>();
  if(!Application.isPlaying||c.CurrentScreen==AppScreen.Startup)throw new Exception("Wait for Play mode initialization.");
  
  c.modals.HideAll();c.startup.gameObject.SetActive(false);c.login.gameObject.SetActive(false);c.gameplay.gameObject.SetActive(false);
  Set(c.account,"Busy",false);Set(c.account,"Message","");
  Set(c.account,"Summary",new AccountSummary{PlayerId="preview-player",DisplayName="BytePop Player",Requirements=BytePop.Tests.AccountRequirementTests.ExampleRules()});
  Set(c.loginController,"State",AuthenticationState.SignedOut);Set(c.loginController,"Status","");Set(c.loginController,"LoginFailed",false);
  if(stage.StartsWith("login")||stage=="ags"||stage=="ags-error"||stage=="connecting")
  {
   c.login.gameObject.SetActive(true);c.login.ShowMenu();c.login.Render(c.loginController);c.login.google.gameObject.SetActive(false);c.login.apple.gameObject.SetActive(false);c.login.quit.gameObject.SetActive(true);
   if(stage=="login-android"){c.login.google.gameObject.SetActive(true);c.login.google.SetBusy(false);}
   if(stage=="login-ios"){c.login.apple.gameObject.SetActive(true);c.login.apple.SetBusy(false);c.login.quit.gameObject.SetActive(false);}
   if(stage=="ags"||stage=="ags-error"){c.login.ShowEmail();c.login.emailForm.email.input.text="player@example.com";if(stage=="ags-error")c.login.emailForm.message.Set("Login failed. Check your email and password, then try again.",true);}
   if(stage=="connecting"){Set(c.loginController,"State",AuthenticationState.SigningIn);Set(c.loginController,"Status","Signing in with Device ID…");c.login.Render(c.loginController);c.login.google.gameObject.SetActive(false);c.login.apple.gameObject.SetActive(false);}
  }
  else
  {
   c.gameplay.gameObject.SetActive(true);c.gameplay.InputBlocked=true;c.gameplay.Refresh();
   var pages=(MobilePages)typeof(ApplicationFlow).GetField("pages",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(c);
   pages.Show(stage=="profile"?BytePopTab.Profile:BytePopTab.Play);pages.RenderPlayer(c.session.Game,c.loginController);
   ModalControllerBase modal=null;
   if(stage=="profile")Inside((RectTransform)c.gameplay.navigation.transform,c.GetComponentInChildren<PortraitLayout>(true).safeArea,stage);
   if(stage=="how"){modal=c.modals.howToPlay;c.modals.howToPlay.Display(c.session.Game);}
   if(stage.StartsWith("link"))
   {
    modal=c.modals.linkAccount;c.modals.linkAccount.Display(c.account);
    var b=stage=="link-ios"?c.modals.linkAccount.apple:c.modals.linkAccount.google;
    b.gameObject.SetActive(true);b.SetBusy(false);
    if(stage=="link-error"){c.modals.linkAccount.status.Set("Could not load account details. Please retry.",true);b.SetBusy(true);c.modals.linkAccount.upgrade.SetBusy(true);c.modals.linkAccount.retry.gameObject.SetActive(true);}
   }
   if(stage=="upgrade"){modal=c.modals.upgrade;c.modals.upgrade.Display(c.account);}
   if(modal!=null){c.modals.Show(modal);modal.gameObject.SetActive(true);}
  }
  Canvas.ForceUpdateCanvases();return "Visual-only fixture: "+stage+". No authentication or persistence calls.";
 }
}




