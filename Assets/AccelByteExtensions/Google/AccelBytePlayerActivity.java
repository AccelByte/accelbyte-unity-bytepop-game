// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager
package com.accelbyte.googlesigninlib;
import com.unity3d.player.UnityPlayerActivity;
import android.os.Bundle;
import android.content.Intent;

import com.accelbyte.googlesigninlib.AccelByteGoogleSignIn;

import static com.accelbyte.googlesigninlib.AccelByteConst.REQUEST_AUTHORIZE;

public class AccelBytePlayerActivity extends UnityPlayerActivity
{
    protected void onCreate(Bundle savedInstanceState)
    {
        super.onCreate(savedInstanceState);
    }
  
    protected void onActivityResult(int requestCode, int resultCode, Intent data)
    {
        super.onActivityResult(requestCode, resultCode, data);

        if (requestCode == REQUEST_AUTHORIZE)
        {
            AccelByteGoogleSignIn.getInstance().onActivityResult(resultCode, data, this);
        }
    }
}