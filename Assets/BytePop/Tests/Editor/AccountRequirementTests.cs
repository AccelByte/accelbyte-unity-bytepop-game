using System.Collections.Generic;
using NUnit.Framework;
using AccelByte.Core;
using AccelByte.Models;
using BytePop.AGS.Access.AccountLinking;
using BytePop.AGS.Access.Authentication;
namespace BytePop.Tests
{
 public sealed class AccountRequirementTests
 {
  public static UpgradeRequirements ExampleRules()=>AccountLinkingWrapper.MapRequirements(new InputValidation{data=new[]{
   new DataInputValidation{field="username",validation=new Validation{minLength=3,maxLength=48,allowLetter=true,allowDigit=true,specialCharacters=new[]{"_","-"},specialCharacterLocation="middle",regex=@"^[A-Za-z0-9](?:[A-Za-z0-9_-]*[A-Za-z0-9])?$"}},
   new DataInputValidation{field="displayName",validation=new Validation{minLength=3,maxLength=48,allowLetter=true,allowDigit=true,allowSpace=true,specialCharacters=new[]{"-"},regex=@"^[A-Za-z0-9][A-Za-z0-9 -]*$"}},
   new DataInputValidation{field="uniqueDisplayName",validation=new Validation{minLength=3,maxLength=48,allowLetter=true,allowDigit=true,regex=@"^[A-Za-z0-9]+$"}},
   new DataInputValidation{field="email",validation=new Validation{minLength=3,maxLength=256,regex=@"^[^@\s]+@[^@\s]+\.[^@\s]+$"}},
   new DataInputValidation{field="password",validation=new Validation{minLength=8,maxLength=32,minCharType=3,maxRepeatingAlphaNum=2,maxRepeatingSpecialCharacter=2,regex=@"^(?:(?=.*[A-Z])(?=.*[a-z])(?=.*[0-9])|(?=.*[A-Z])(?=.*[a-z])(?=.*[^a-zA-Z0-9])|(?=.*[A-Z])(?=.*[0-9])(?=.*[^a-zA-Z0-9])|(?=.*[a-z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]))(?!.*(.)\1{2,})[^\s]+$"}}
  }});
  [Test]public void HintsUseConfiguredBoundsAndCharacterTypes(){var r=ExampleRules();Assert.That(r.Hint(AccountField.Username),Does.Contain("3–48"));Assert.That(r.Hint(AccountField.Password),Does.Contain("8–32"));Assert.That(r.Hint(AccountField.Password),Does.Contain("Use 3"));Assert.That(r.Hint(AccountField.Password),Does.Contain("No 3 identical"));}
  [Test]public void PolicyIsNotHardcoded(){var r=AccountLinkingWrapper.MapRequirements(new InputValidation{data=new[]{new DataInputValidation{field="password",validation=new Validation{minLength=12,maxLength=64,minCharType=4,allowUnicode=true}}}});Assert.That(r.Hint(AccountField.Password),Does.Contain("12–64"));Assert.That(r.Validate(AccountField.Password,"12345678901"),Does.Contain("12"));}
  [Test]public void StructuredRulesStillWorkWhenServerOmitsRegex(){var r=ExampleRules();r.Password.Pattern=null;Assert.That(r.Validate(AccountField.Password,"lowercase-only"),Does.Contain("Use 3"));Assert.That(r.Validate(AccountField.Password,"Strong-Password1"),Is.Null);Assert.That(r.Validate(AccountField.Password,"AAA-goodPass1"),Does.Contain("identical"));}
  [Test]public void MissingClientReturnsRetryableAccountError(){var go=new UnityEngine.GameObject("Missing account client");try{var wrapper=go.AddComponent<AccountLinkingWrapper>();bool completed=false;wrapper.Refresh((result,summary)=>{completed=true;Assert.That(result.Success,Is.False);Assert.That(result.Message,Does.Contain("retry"));});Assert.That(completed,Is.True);}finally{UnityEngine.Object.DestroyImmediate(go);}}
  [TestCase(ErrorCode.EmailAlreadyUsed,AccountField.Email,"another email")][TestCase(ErrorCode.UserNameAlreadyUsedException,AccountField.Username,"different username")]
  public void ConflictsOfferAnAction(ErrorCode code,AccountField field,string action){var r=AccountErrorMessages.Format(new Error(code),ExampleRules());Assert.That(r.Field,Is.EqualTo(field));Assert.That(r.Message,Does.Contain(action));}
  [Test]public void PasswordFailureExplainsRequirementsWithoutEchoingInput(){var e=new Error(ErrorCode.BadRequest,"invalid input",new Dictionary<string,object>{{"field","password"},{"value","Secret-Test-123"}});var r=AccountErrorMessages.Format(e,ExampleRules());Assert.That(r.Field,Is.EqualTo(AccountField.Password));Assert.That(r.Message,Does.Contain("8–32"));Assert.That(r.Message,Does.Not.Contain("Secret-Test-123"));}
  [Test]public void InvalidCodeExplainsHowToRecover(){var r=AccountErrorMessages.Format(new Error(ErrorCode.BadRequest,"invalid verification code abcSECRET"),ExampleRules(),false,"abcSECRET");Assert.That(r.Field,Is.EqualTo(AccountField.Code));Assert.That(r.Message,Does.Contain("Send Code"));Assert.That(r.Message,Does.Not.Contain("abcSECRET"));}
  [Test]public void NestedErrorIsRecognized(){var r=AccountErrorMessages.Format(new Error(ErrorCode.BadRequest,"request failed",null,new Error(ErrorCode.EmailAlreadyUsed)),ExampleRules());Assert.That(r.Field,Is.EqualTo(AccountField.Email));}
  [TestCase(ErrorCode.HttpTooManyRequests,"Wait")][TestCase(ErrorCode.NetworkError,"connection")][TestCase(ErrorCode.ServiceUnavailable,"shortly")]
  public void TransientErrorsOfferRecovery(ErrorCode code,string action){Assert.That(AccountErrorMessages.Format(new Error(code),ExampleRules()).Message,Does.Contain(action));}
  [Test]public void UpgradePayloadUsesUsernameForBothDisplayNames()
  {var r=AccountLinkingWrapper.CreateUpgradeRequest("BytePopPlayer","test@example.com","test-password","Mixed-Code");Assert.That(r.displayName,Is.EqualTo(r.username));Assert.That(r.UniqueDisplayName,Is.EqualTo(r.username));var attribute=(System.Runtime.Serialization.DataMemberAttribute)System.Attribute.GetCustomAttribute(r.GetType().GetField("UniqueDisplayName"),typeof(System.Runtime.Serialization.DataMemberAttribute));Assert.That(attribute.Name,Is.EqualTo("uniqueDisplayName"));}
  [Test]public void MissingUniqueDisplayNameShowsBackendDetailWithoutUserId()
  {var r=AccountErrorMessages.Format(new Error((ErrorCode)20002,"unable to upgrade headless account with verification code: validation error, userID: 00112233445566778899aabbccddeeff, details: uniqueDisplayName can not be empty"),ExampleRules());Assert.That(r.Message,Does.Contain("Unique display name can not be empty"));Assert.That(r.Message,Does.Not.Contain("00112233445566778899aabbccddeeff"));Assert.That(r.Field,Is.EqualTo(AccountField.Username));}
  [Test]public void UnmappedBackendMessageIsPreserved()
  {var r=AccountErrorMessages.Format(new Error((ErrorCode)20002,"Account upgrade is disabled for this namespace"),null);Assert.That(r.Message,Is.EqualTo("Account upgrade is disabled for this namespace"));}
  [Test]public void SubmittedSecretsAreRemovedFromBackendReason()
  {var r=AccountErrorMessages.Format(new Error((ErrorCode)20002,"Request rejected for SecretPassword and CodeSecret"),null,false,"SecretPassword","CodeSecret");Assert.That(r.Message,Does.Contain("Request rejected"));Assert.That(r.Message,Does.Not.Contain("SecretPassword"));Assert.That(r.Message,Does.Not.Contain("CodeSecret"));}
  [TestCase("BytePop_Player")][TestCase("BytePop-Player")][TestCase("BytePop Player")][TestCase("Byte.Pop")][TestCase("BytePop!")]
  public void SharedNameRejectsSymbolsEvenIfUsernameAloneAllowsThem(string value){var rules=ExampleRules();Assert.That(rules.Validate(AccountField.Username,value),Does.Contain("letters and numbers only"));Assert.That(rules.Hint(AccountField.Username),Does.Contain("no spaces or symbols"));}
  [TestCase("BytePop123")][TestCase("ABC")][TestCase("abc")]
  public void SharedNameAcceptsEnglishLettersAndNumbers(string value){Assert.That(ExampleRules().Validate(AccountField.Username,value),Is.Null);}
  [Test]public void SharedNameUsesIntersectionOfAllLengthBounds(){var r=ExampleRules();r.DisplayName.MinLength=5;r.DisplayName.MaxLength=32;r.UniqueDisplayName.MinLength=6;r.UniqueDisplayName.MaxLength=16;Assert.That(r.Hint(AccountField.Username),Does.Contain("6–16"));Assert.That(r.Validate(AccountField.Username,"abcde"),Does.Contain("6"));Assert.That(r.Validate(AccountField.Username,"abcdefghijklmnopq"),Does.Contain("16"));Assert.That(r.Validate(AccountField.Username,"Player123"),Is.Null);}
  [Test]public void SharedNameStillChecksEachBackendPattern(){var r=ExampleRules();r.DisplayName.Pattern="^[A-Z][A-Za-z0-9]+$";Assert.That(r.Validate(AccountField.Username,"player123"),Does.Contain("display name"));r.DisplayName.Pattern=null;r.UniqueDisplayName.Pattern="^[A-Z][A-Za-z0-9]+$";Assert.That(r.Validate(AccountField.Username,"player123"),Does.Contain("unique display name"));}
  [Test]public void UnknownErrorNeverDisplaysPayload(){var r=AccountErrorMessages.Format(new Error(ErrorCode.BadRequest,"{token: SECRET_TOKEN, request: SECRET_REQUEST}"),null);Assert.That(r.Message,Does.Not.Contain("SECRET"));}
 }
}
