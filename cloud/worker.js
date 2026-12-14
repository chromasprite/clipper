const TYPE = "video/mp4";
const encoder = new TextEncoder();

const text = (body, status = 200) => new Response(body, { status, headers: { "Content-Type": "text/plain; charset=utf-8", "Cache-Control": "no-store" } });

const hex = buffer => [...new Uint8Array(buffer)].map(byte => byte.toString(16).padStart(2, "0")).join("");

const sha256 = async value => hex(await crypto.subtle.digest("SHA-256", encoder.encode(value)));

const hmac = async (key, value) => crypto.subtle.sign("HMAC", await crypto.subtle.importKey("raw", key, { name: "HMAC", hash: "SHA-256" }, false, ["sign"]), encoder.encode(value));

const bearer = request => (request.headers.get("Authorization") || "").replace(/^Bearer /, "");

async function allowed(request, env) {
  const sent = await sha256(bearer(request));
  for (const token of (env.UPLOAD_TOKENS || "").split(",").map(value => value.trim()).filter(value => value.length >= 24))
    if (await sha256(token) === sent)
      return true;
  return await env.CLIPS.head(`keys/${sent}`) !== null;
}

export async function presign(env, key, size, now) {
  const date = now.toISOString().replace(/[-:]|\.\d{3}/g, "");
  const scope = `${date.slice(0, 8)}/auto/s3/aws4_request`;
  const host = `${env.ACCOUNT_ID}.r2.cloudflarestorage.com`;
  const path = `/${env.BUCKET_NAME}/${key}`;
  const query = new URLSearchParams({
    "X-Amz-Algorithm": "AWS4-HMAC-SHA256",
    "X-Amz-Credential": `${env.R2_ACCESS_KEY_ID}/${scope}`,
    "X-Amz-Date": date,
    "X-Amz-Expires": "3600",
    "X-Amz-SignedHeaders": "content-length;content-type;host"
  }).toString();
  const request = `PUT\n${path}\n${query}\ncontent-length:${size}\ncontent-type:${TYPE}\nhost:${host}\n\ncontent-length;content-type;host\nUNSIGNED-PAYLOAD`;
  let signing = encoder.encode(`AWS4${env.R2_SECRET_ACCESS_KEY}`);
  for (const part of scope.split("/"))
    signing = await hmac(signing, part);
  return `https://${host}${path}?${query}&X-Amz-Signature=${hex(await hmac(signing, `AWS4-HMAC-SHA256\n${date}\n${scope}\n${await sha256(request)}`))}`;
}

async function used(env) {
  let total = 0;
  let cursor;
  do {
    const page = await env.CLIPS.list({ cursor });
    total += page.objects.reduce((sum, object) => sum + object.size, 0);
    cursor = page.truncated ? page.cursor : undefined;
  } while (cursor);
  return total;
}

async function api(request, env, url) {
  if (request.method === "POST" && url.pathname === "/api/join") {
    const invite = (env.INVITE_CODE || "").trim();
    if (invite.length < 12 || bearer(request).length < 24 || await sha256(await request.text()) !== await sha256(invite))
      return text("That invite code was not accepted.", 401);
    await env.CLIPS.put(`keys/${await sha256(bearer(request))}`, "");
    return text("Joined.");
  }

  if (!await allowed(request, env))
    return text("Add your invite code in Settings, Cloud.", 401);

  if (request.method === "GET" && url.pathname === "/api/usage")
    return text(`${await used(env)} ${env.QUOTA_BYTES}`);

  if (request.method === "POST" && url.pathname === "/api/upload") {
    const size = Number(await request.text());
    if (!Number.isSafeInteger(size) || size <= 0)
      return text("Invalid file size.", 400);
    if (size > Number(env.MAX_BYTES))
      return text(`That clip is larger than the ${Math.floor(env.MAX_BYTES / 1e6)} MB upload limit.`, 413);
    if (await used(env) + size > Number(env.QUOTA_BYTES))
      return text("Cloud storage is full. Nothing was uploaded or deleted.", 507);
    const id = btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16)))).replace(/\+/g, "-").replace(/\//g, "_").replace(/=/g, "");
    return text(`${id}\n${await presign(env, `${id}.mp4`, size, new Date())}`);
  }

  if (request.method === "POST" && url.pathname === "/api/complete") {
    const id = await request.text();
    if (!/^[A-Za-z0-9_-]{22}$/.test(id))
      return text("Invalid upload.", 400);
    const start = await env.CLIPS.get(`${id}.mp4`, { range: { offset: 4, length: 4 } });
    if (!start)
      return text("The upload did not arrive.", 404);
    if (await start.text() !== "ftyp") {
      await env.CLIPS.delete(`${id}.mp4`);
      return text("That file is not an MP4 video.", 415);
    }
    return text(`${url.origin}/v/${id}.mp4`);
  }

  return text("Not found.", 404);
}

async function video(request, env, key) {
  if (request.method !== "GET" && request.method !== "HEAD")
    return new Response(null, { status: 405, headers: { Allow: "GET, HEAD" } });
  const object = await env.CLIPS.head(key);
  if (!object)
    return text("Not found.", 404);

  const headers = new Headers({
    "Content-Type": TYPE,
    "Content-Disposition": "inline",
    "Accept-Ranges": "bytes",
    "Cache-Control": "public, max-age=86400",
    "X-Content-Type-Options": "nosniff",
    ETag: object.httpEtag
  });
  const range = request.method === "GET" && /^bytes=(\d*)-(\d*)$/.exec(request.headers.get("Range") || "");
  let start = 0;
  let end = object.size - 1;
  let status = 200;

  if (range && (range[1] || range[2])) {
    start = range[1] ? Number(range[1]) : Math.max(0, object.size - Number(range[2]));
    if (range[1] && range[2])
      end = Math.min(Number(range[2]), end);
    if (start > end) {
      headers.set("Content-Range", `bytes */${object.size}`);
      return new Response(null, { status: 416, headers });
    }
    headers.set("Content-Range", `bytes ${start}-${end}/${object.size}`);
    status = 206;
  }

  headers.set("Content-Length", String(end - start + 1));
  if (request.method === "HEAD")
    return new Response(null, { status, headers });
  return new Response((await env.CLIPS.get(key, { range: { offset: start, length: end - start + 1 } })).body, { status, headers });
}

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const match = /^\/v\/([A-Za-z0-9_-]{22}\.mp4)$/.exec(url.pathname);
    if (match)
      return video(request, env, match[1]);
    if (url.pathname.startsWith("/api/"))
      return api(request, env, url);
    return text("Not found.", 404);
  }
};
