// Copyright (c) 2024 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

using AccelByte.Core;
using AccelByte.Models;
using AppleAuth;
using AppleAuth.Enums;
using AppleAuth.Interfaces;
using AppleAuth.Native;
using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AccelByte.ThirdParties.Apple
{
    public class AppleExtension
    {
        public static IGetAppleIdToken GetAppleIdTokenImplementator;
        static IAppleAuthManager appleAuthManager;

        static bool isInitialized = false;

        static AppleExtension()
        {
            if (!isInitialized)
            {
                Initialize();
            }

            GetAppleIdTokenImplementator = new DefaultGetAppleIdTokenImp();
        }

        /// <summary>
        /// Initialize Apple Auth Manager
        /// </summary>
        public static void Initialize()
        {
            if (AppleAuthManager.IsCurrentPlatformSupported)
            {
                var deserializer = new PayloadDeserializer();
                appleAuthManager = new AppleAuthManager(deserializer);
            }

            isInitialized = true;
        }

        /// <summary>
        /// Get Apple sign in token
        /// </summary>
        /// <returns>AccelByteResult contains Id Token if success, else it contains Error</returns>
        public static AccelByteResult<GetAppleTokenResult, AccelByteAppleError> GetSignInToken(int timeoutInMs = 60000)
        {
            const string exceptionErrorPrefix = "Exception Error: ";
            var retval = new AccelByteResult<GetAppleTokenResult, AccelByteAppleError>();
            var loginArgs = new AppleAuthLoginArgs(LoginOptions.IncludeEmail | LoginOptions.IncludeFullName);

            var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.CancelAfter(TimeSpan.FromMilliseconds(timeoutInMs));
            try
            {
                Task.Run(() =>
                {
                    return GetAppleIdTokenImplementator.FetchAppleIdToken(appleAuthManager, loginArgs, cancellationTokenSource).Result
                            .OnSuccess(result =>
                            {
                                try
                                {
                                    var appleIDCred = result as IAppleIDCredential;
                                    var idToken = Encoding.UTF8.GetString(appleIDCred.IdentityToken, 0, appleIDCred.IdentityToken.Length);

                                    var resultModel = new GetAppleTokenResult()
                                    {
                                        AppleIdToken = idToken
                                    };
                                    retval.Resolve(resultModel);
                                }
                                catch (Exception ex)
                                {
                                    var errorMsg = exceptionErrorPrefix + ex.Message;
                                    AccelByteDebug.LogWarning(errorMsg);
                                    var err = new AccelByteAppleError(AccelByte.Core.ErrorCode.ErrorFromException, message: ex.Message);
                                    retval.Reject(err);
                                }
                            })
                            .OnFailed(error =>
                            {
                                var errorMsg = "Failed to Login with Apple Id: " + error.Message;
                                AccelByteDebug.LogWarning(errorMsg);
                                retval.Reject(error);
                            });
                }, cancellationTokenSource.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var errorMsg = exceptionErrorPrefix + ex.Message;
                AccelByteDebug.LogWarning(errorMsg);
                var err = new AccelByteAppleError(AccelByte.Core.ErrorCode.ErrorFromException, message: ex.Message);
                retval.Reject(err);
            }

            return retval;
        }
    }
}
