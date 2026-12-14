# Clipper Cloud

A Cloudflare Worker and R2 bucket that host clips uploaded from Clipper.

## How it works

1. Clipper asks the Worker for an upload slot, using your upload key.
2. The Worker checks the key, size and remaining space, then returns a one-hour upload link for R2.
3. Clipper sends the video straight to R2.
4. The Worker checks the file is an MP4 and returns `https://<worker>/v/<random id>.mp4`.

No database is used. Nothing expires unless you add an R2 lifecycle rule. When storage is full, new uploads are refused.

## Setup in the Cloudflare dashboard

Menu names may differ slightly.

1. Make a free account at cloudflare.com.
2. Open **Storage & databases > R2 > Overview** and complete the checkout. Expect to be asked for a card or PayPal.
3. **Create bucket** named `clipper-clips`, Standard storage. Leave public access off and add no expiry rules.
4. In R2, open **Manage API tokens** and create a token with **Object Read & Write**, limited to `clipper-clips`. Copy the Access Key ID and Secret Access Key. Copy your Account ID from the R2 overview.
5. Open **Workers & Pages > Create**, choose the Hello World Worker, name it `clipper-cloud` and deploy.
6. **Edit code**, replace everything with the contents of `worker.js`, and deploy.
7. In the Worker's **Settings > Bindings**, add an R2 bucket binding: name `CLIPS`, bucket `clipper-clips`.
8. In **Settings > Variables and Secrets**, add:

| Name | Type | Value |
|---|---|---|
| `BUCKET_NAME` | Text | `clipper-clips` |
| `MAX_BYTES` | Text | `1000000000` |
| `QUOTA_BYTES` | Text | `9500000000` |
| `ACCOUNT_ID` | Secret | your Account ID |
| `R2_ACCESS_KEY_ID` | Secret | from step 4 |
| `R2_SECRET_ACCESS_KEY` | Secret | from step 4 |
| `INVITE_CODE` | Secret | a password you make up, at least 12 characters |

Clipper makes each person's upload key the first time it starts. A friend types the invite code into **Settings > Cloud > Invite code** once, and Clipper registers their key by itself. Only give the code to people you want uploading, and never put it in this repository.

Registered keys are stored in the bucket under `keys/`. To remove someone, change `INVITE_CODE` and delete everything under `keys/`, then send the new code to the people you are keeping. `UPLOAD_TOKENS` (keys separated by commas) still works if you would rather add keys by hand.

9. In Clipper, open **Settings > Cloud**, enter the invite code, press **Check storage**, then **Apply settings**. The app always connects to `https://clipper-cloud.chromasprite.workers.dev`. To use your own Worker, change `Server` in `Cloud.cs` and rebuild.

Never put these keys or secrets in this repository.

## Setup with the command line instead

Needs Node.js. Do steps 1, 2 and 4 above, then in this folder:

    npx wrangler login
    npx wrangler r2 bucket create clipper-clips
    npx wrangler deploy
    npx wrangler secret put ACCOUNT_ID
    npx wrangler secret put R2_ACCESS_KEY_ID
    npx wrangler secret put R2_SECRET_ACCESS_KEY
    npx wrangler secret put INVITE_CODE

## Test after deploying

1. **Settings > Cloud > Check storage** shows `0.00 of 9.5 GB used`.
2. Upload a short clip and paste the link in Discord. It should play in the chat.
3. Try a 30 second and a 60 second clip, and skip around in each.
4. Enter a wrong key and check the upload is refused.

## Limits

- R2 free tier: 10 GB-month storage, 1 million writes and 10 million reads a month. See https://developers.cloudflare.com/r2/pricing/
- Workers free plan: 100,000 requests a day. See https://developers.cloudflare.com/workers/platform/limits
- Going over R2's free tier is billed. The storage cap here only counts this bucket.
- Delete clips by hand in the R2 dashboard if you ever need to.
