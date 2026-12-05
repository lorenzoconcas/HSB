// FileDrop, browser side. The API it talks to is described in README.md.
// No token in the code of the page: the session travels in a cookie, which the browser sends on its own,
// for downloads and for the WebSocket too.

const $ = id => document.getElementById(id);
const MAX_PARALLEL = 3;

let user = null;          // { username, role }
let files = [];
let registering = false;
let socket = null;
let retry = null;
const queue = [];         // uploads waiting
const running = new Set();

class ApiError extends Error {
  constructor(status, message) {
    super(message);
    this.status = status;
  }
}

function describe(status, body) {
  if (status === 0) return "the server cannot be reached";
  if (status === 403) return "your role does not allow it";
  if (status === 413) return "the file is too large";
  if (status === 429) return "too many attempts, try again shortly";
  if (body && typeof body.error === "string" && body.error !== "Unauthorized") return body.error;
  if (status === 401) return "not logged in, or the login has expired";
  if (status === 404) return "not found";
  return `error ${status}`;
}

function parse(text) {
  try { return JSON.parse(text); } catch { return null; }
}

async function api(method, path, body) {
  let response;
  try {
    response = await fetch(path, {
      method,
      headers: body ? { "Content-Type": "application/json" } : {},
      body: body ? JSON.stringify(body) : undefined
    });
  } catch {
    throw new ApiError(0, describe(0));
  }

  const data = parse(await response.text());
  if (!response.ok) throw new ApiError(response.status, describe(response.status, data));
  return data;
}

function element(tag, properties = {}, ...children) {
  const node = Object.assign(document.createElement(tag), properties);
  node.append(...children);
  return node;
}

let toastTimer;
function toast(message) {
  $("toast").textContent = message;
  $("toast").hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => $("toast").hidden = true, 3500);
}

function size(bytes) {
  const units = ["B", "KB", "MB", "GB", "TB"];
  let i = 0;
  while (bytes >= 1024 && i < units.length - 1) { bytes /= 1024; i++; }
  return `${bytes.toLocaleString("en-GB", { maximumFractionDigits: i ? 1 : 0 })} ${units[i]}`;
}

const fileUrl = name => "/api/files/" + encodeURIComponent(name);
const isAdmin = () => user?.role === "admin";
const isUser = value => typeof value?.username === "string" && typeof value?.role === "string";

// ---- views ------------------------------------------------------------------------------------------

function showAuth(message) {
  user = null;
  files = [];
  queue.length = 0;
  running.forEach(request => request.abort());
  disconnect();
  $("uploads").replaceChildren();
  $("files").replaceChildren();
  $("account").hidden = $("drive").hidden = true;
  $("auth").hidden = false;
  setMode(false);
  if (message) authError(message);
  $("auth-form").elements.username.focus();
}

function showDrive(me) {
  if (!isUser(me)) return showAuth("The server did not say who you are: check its answers against README.md.");
  user = me;
  $("auth").hidden = true;
  $("account").hidden = $("drive").hidden = false;
  $("who").textContent = me.username;
  $("role").textContent = me.role;
  $("dropzone").hidden = !isAdmin();
  $("readonly").hidden = isAdmin();
  $("filter").value = "";
  refresh();
  connect();
}

function setMode(register) {
  registering = register;
  $("auth-title").textContent = register ? "Register" : "Log in";
  $("auth-submit").textContent = register ? "Create account" : "Log in";
  $("auth-question").textContent = register ? "Already have an account?" : "No account yet?";
  $("auth-switch").textContent = register ? "Log in" : "Register";
  $("auth-form").elements.password.autocomplete = register ? "new-password" : "current-password";
  $("auth-error").hidden = true;
}

function authError(message) {
  $("auth-error").textContent = message;
  $("auth-error").hidden = false;
}

const expired = () => showAuth("Your session has expired: log in again.");

// a 401 on any call means the session is no longer valid
function handle(error) {
  if (error.status === 401) expired();
  else toast(error.message);
}

$("auth-switch").onclick = () => setMode(!registering);

$("auth-form").onsubmit = async event => {
  event.preventDefault();
  const form = event.target;
  const credentials = { username: form.elements.username.value.trim(), password: form.elements.password.value };
  $("auth-submit").disabled = true;
  $("auth-error").hidden = true;
  try {
    if (registering) await api("POST", "/auth/register", credentials);
    const me = await api("POST", "/auth/login", credentials);
    form.reset();
    showDrive(me);
  } catch (error) {
    authError(error.message);
  } finally {
    $("auth-submit").disabled = false;
  }
};

$("logout").onclick = async () => {
  try {
    await api("POST", "/auth/logout");
    showAuth();
  } catch (error) {
    handle(error);
  }
};

// ---- list -----------------------------------------------------------------------------------------

async function refresh() {
  if (!user) return;
  try {
    const list = await api("GET", "/api/files");
    if (!user) return;
    if (!Array.isArray(list)) throw new ApiError(200, "the server did not return a list");
    files = list;
    $("drive-error").hidden = true;
    render();
  } catch (error) {
    if (error.status === 401) return expired();
    $("drive-error").textContent = `Cannot read the list: ${error.message}`;
    $("drive-error").hidden = false;
  }
}

function render() {
  const wanted = $("filter").value.trim().toLowerCase();
  const shown = files.filter(file => file.name.toLowerCase().includes(wanted));
  $("count").textContent = files.length ? `(${files.length})` : "";
  $("empty").textContent = files.length ? "No file with this name." : "There are no files yet.";
  $("empty").hidden = shown.length > 0;

  $("files").replaceChildren(...shown.map(file => {
    const when = new Date(file.modified).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "short" });
    const info = element("div", { className: "info" },
      element("a", { className: "name", href: fileUrl(file.name), download: file.name, textContent: file.name }),
      element("small", { textContent: `${size(file.size)} · ${when}` }));
    const row = element("li", { className: "row" }, info);
    if (isAdmin()) {
      row.append(element("button", { type: "button", className: "danger", textContent: "Delete", onclick: () => remove(file.name) }));
    }
    return row;
  }));
}

async function remove(name) {
  if (!confirm(`Delete "${name}"?`)) return;
  try {
    await api("DELETE", fileUrl(name));
  } catch (error) {
    handle(error);
  }
  refresh();
}

$("filter").oninput = render;
$("reload").onclick = refresh;

// ---- upload -----------------------------------------------------------------------------------------

function enqueue(list) {
  if (!isAdmin()) return;
  for (const file of list) {
    const bar = element("progress", { max: 1, value: 0 });
    const status = element("small", { textContent: "queued" });
    const action = element("button", { type: "button", className: "ghost", textContent: "Cancel" });
    const row = element("li", { className: "row" },
      element("div", { className: "info" }, element("span", { className: "name", textContent: file.name }), bar, status),
      action);
    const job = { file, bar, status, action, row };
    action.onclick = () => {
      const waiting = queue.indexOf(job);
      if (waiting >= 0) { queue.splice(waiting, 1); row.remove(); }
      else job.request?.abort();
    };
    $("uploads").append(row);
    queue.push(job);
  }
  pump();
}

function pump() {
  while (running.size < MAX_PARALLEL && queue.length) send(queue.shift());
}

// XMLHttpRequest rather than fetch: it reports the progress of the upload
function send(job) {
  const request = job.request = new XMLHttpRequest();
  running.add(request);
  request.open("PUT", fileUrl(job.file.name));
  request.setRequestHeader("Content-Type", "application/octet-stream");

  request.upload.onprogress = event => {
    job.bar.value = event.loaded / event.total;
    job.status.textContent = `${size(event.loaded)} of ${size(event.total)}`;
  };

  const fail = message => {
    job.row.classList.add("failed");
    job.bar.remove();
    job.status.textContent = message;
    job.action.textContent = "Dismiss";
    job.action.onclick = () => job.row.remove();
  };

  request.onload = () => {
    if (request.status === 201) job.row.remove();
    else if (request.status === 401) expired();
    else fail(describe(request.status, parse(request.responseText)));
  };
  request.onerror = () => fail("the connection was lost");
  request.onabort = () => fail("cancelled");
  request.onloadend = () => {
    running.delete(request);
    if (user) { refresh(); pump(); }
  };

  job.status.textContent = "uploading";
  request.send(job.file);
}

$("picker").onchange = event => {
  enqueue(event.target.files);
  event.target.value = "";
};

const dropzone = $("dropzone");
dropzone.ondragover = event => { event.preventDefault(); dropzone.classList.add("over"); };
dropzone.ondragleave = event => { if (!dropzone.contains(event.relatedTarget)) dropzone.classList.remove("over"); };
dropzone.ondrop = event => {
  event.preventDefault();
  dropzone.classList.remove("over");
  enqueue(event.dataTransfer.files);
};
// a file dropped outside the box must not navigate away
addEventListener("dragover", event => event.preventDefault());
addEventListener("drop", event => event.preventDefault());

addEventListener("beforeunload", event => { if (running.size || queue.length) event.preventDefault(); });

// ---- live updates ------------------------------------------------------------------------------------

function connect(delay = 1000) {
  disconnect();
  const current = socket = new WebSocket(`${location.protocol === "https:" ? "wss" : "ws"}://${location.host}/api/events`);
  let opened = false;
  current.onopen = () => {
    opened = true;
    $("live").classList.add("on");
    $("live").title = "Live updates on";
    refresh();
  };
  current.onmessage = event => {
    if (parse(event.data)?.type === "files-changed") refresh();
  };
  current.onclose = () => {
    if (socket !== current || !user) return;
    $("live").classList.remove("on");
    $("live").title = "Live updates off";
    // wait longer and longer while the server does not answer
    const next = opened ? 1000 : Math.min(delay * 2, 30000);
    retry = setTimeout(() => connect(next), next);
  };
}

function disconnect() {
  clearTimeout(retry);
  const current = socket;
  socket = null;
  current?.close();
  $("live").classList.remove("on");
}

// coming back to the page (after a phone slept, say) the list may be old
document.addEventListener("visibilitychange", () => { if (!document.hidden) refresh(); });

// ---- start ------------------------------------------------------------------------------------------

api("GET", "/auth/me")
  .then(showDrive)
  .catch(error => showAuth(error.status === 401 || error.status === 404 ? "" : error.message));
