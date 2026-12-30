// Copyright (c) 2024 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

using AccelByte.Models;
using AppleAuth;
using AppleAuth.Extensions;
using AppleAuth.Interfaces;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace AccelByte.ThirdParties.Apple
{
    public class DefaultGetAppleIdTokenImp : IGetAppleIdToken
    {
        public async Task<AccelByteResult<ICredential, AccelByteAppleError>> FetchAppleIdToken(IAppleAuthManager appleAuthManager, AppleAuthLoginArgs loginArgs, CancellationTokenSource cancellationTokenSource)
        {
            bool isDone = false;
            var retval = new AccelByteResult<ICredential, AccelByteAppleError>();            
            try
            {
                appleAuthManager.LoginWithAppleId(
                    loginArgs,
                    credential =>
                    {
                        retval.Resolve(credential);
                        isDone = true;
                    },
                    error =>
                    {
                        var errorMsg = $"[{error.GetAuthorizationErrorCode()}] : {error.LocalizedDescription}";
                        AccelByteAppleError err = new AccelByteAppleError(AccelByte.Core.ErrorCode.InvalidResponse, error, message: errorMsg);
                        retval.Reject(err);
                        isDone = true;
                    });
            }
            catch (System.Exception ex)
            {
                AccelByteAppleError err = new AccelByteAppleError(AccelByte.Core.ErrorCode.ErrorFromException, message: ex.Message);
                retval.Reject(err);
                return retval;
            }

            while (!isDone)
            {
                if (cancellationTokenSource.IsCancellationRequested)
                {
                    throw new OperationCanceledException("FetchAppleIdToken Timeout", cancellationTokenSource.Token);
                }

                await Task.Delay(100);
            }

            return retval;
        }
    }
}
