// HttpServer Web 前端:落地页 + 目录浏览 单页应用(SPA)。
// 数据全部来自 /.httpfs-api JSON 接口;所有 innerHTML 注入都必须经 esc() 转义以防 XSS。
(function () {
  'use strict';

  // ---- 多语言 ----
  // i18n 来自 /web/strings.json;加载失败用内联简体兜底。
  const FALLBACK_ZH = {
    title: '文件服务器', home: '首页', sharedDirectories: '共享目录', login: '登录', logout: '退出登录',
    username: '用户名', password: '密码', loginTitle: '登录', loginFailed: '用户名或密码错误',
    noDirectories: '没有可访问的目录', loggedInAs: '当前用户', parentDir: '上级目录', name: '名称',
    size: '大小', modified: '修改时间', actions: '操作', folder: '文件夹', empty: '该文件夹为空',
    upload: '上传', uploadHint: '选择文件上传', delete: '删除', rename: '重命名',
    confirmDelete: '确定删除该项?', promptNewName: '新名称:', operationFailed: '操作失败:',
    uploading: '上传中…', uploadSuccess: '上传完成', unauthorized: '未授权', disabled: '该操作已被禁用'
  };
  let i18n = {};
  let lang = 'zh-Hans';

  async function loadStrings() {
    try {
      const r = await fetch('/web/strings.json');
      if (r.ok) { i18n = await r.json(); }
    } catch (_) { /* 用内联兜底 */ }
  }

  function t(key) {
    const table = i18n[lang] || i18n['zh-Hans'] || {};
    if (table[key] != null) return table[key];
    const zh = i18n['zh-Hans'] || {};
    return zh[key] != null ? zh[key] : FALLBACK_ZH[key] != null ? FALLBACK_ZH[key] : key;
  }

  function esc(s) {
    return String(s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  }

  // 名字含引号等字符时用于 onclick 内联字符串的转义
  function escJsonName(s) {
    return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
      .replace(/\\/g, '\\\\').replace(/'/g, "\\'").replace(/"/g, '&quot;');
  }

  // ---- 通用请求 ----
  // 401 说明身份不足,跳转登录页并带回当前路径。
  async function apiGet(url) {
    const r = await fetch(url);
    if (r.status === 401) { location.href = '/login?return=' + encodeURIComponent(location.pathname); throw new Error('unauthorized'); }
    if (!r.ok) throw new Error(r.status);
    return r.json();
  }
  async function apiPost(ep, body) {
    const resp = await fetch('/.httpfs-api/' + ep, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body)
    });
    if (!resp.ok) { const txt = await resp.text(); throw new Error(resp.status + ' ' + (txt || '')); }
  }

  // ---- 目录浏览辅助(移植自原 DirectoryListPage) ----
  function fmtSize(s) {
    if (s === null || s === undefined) return '-';
    const u = ['B', 'KB', 'MB', 'GB', 'TB']; let i = 0, v = s;
    while (v >= 1024 && i < u.length - 1) { v /= 1024; i++; }
    return i === 0 ? s + ' B' : v.toFixed(v >= 100 ? 0 : v >= 10 ? 1 : 2) + ' ' + u[i];
  }
  function link(name, isDir, vpath, sub) {
    const parts = [];
    if (vpath !== '/') parts.push(...vpath.split('/').filter(Boolean));
    if (sub) parts.push(...sub.split('/').filter(Boolean));
    parts.push(name);
    return '/' + parts.map(encodeURIComponent).join('/') + (isDir ? '/' : '');
  }
  function relPath(sub, name) {
    const parts = [];
    if (sub) parts.push(...sub.split('/').filter(Boolean));
    parts.push(name);
    return parts.join('/');
  }

  // 当前浏览上下文(供全局 del/ren 内联调用)
  let curList = null;

  function buildAuthBox(state) {
    const back = encodeURIComponent(location.pathname);
    return state.authenticated
      ? '<div class="userbox"><span class="user">' + esc(t('loggedInAs')) + ': ' + esc(state.username || '') + '</span><a class="auth" href="/logout?return=' + back + '">' + esc(t('logout')) + '</a></div>'
      : '<a class="auth" href="/login?return=' + back + '">' + esc(t('login')) + '</a>';
  }

  function buildCrumbs(list) {
    const crumb = [];
    crumb.push('<a href="/">' + esc(t('home')) + '</a>');
    const segs = (list.sub || '').split('/').filter(Boolean);
    let acc = list.virtualPath === '/' ? '' : list.virtualPath;
    segs.forEach((seg, i) => {
      acc += '/' + seg;
      const href = '/' + acc.split('/').filter(Boolean).map(encodeURIComponent).join('/') + (i < segs.length - 1 ? '/' : '');
      crumb.push(' / <a href="' + href + '">' + esc(seg) + '</a>');
    });
    if (segs.length) crumb.push(' / ');
    return crumb.join('');
  }

  function renderRows(list, showActions, hasVdirs) {
    const content = document.getElementById('content');
    if (!hasVdirs && !list.entries.length) {
      content.innerHTML = '<div class="empty">' + esc(t('empty')) + '</div>';
      return;
    }
    let rows = '<table><thead><tr><th>' + esc(t('name')) + '</th><th>' + esc(t('size')) + '</th><th>' + esc(t('modified')) + '</th>'
      + (showActions ? '<th>' + esc(t('actions')) + '</th>' : '') + '</tr></thead><tbody>';
    if (hasVdirs) {
      list.vdirs.forEach(v => {
        rows += '<tr class="vd"><td class="name">📁 <a href="' + esc(v.href) + '">' + esc(v.path) + '</a></td><td class="dim">' + esc(t('folder')) + '</td><td class="dim">-</td>'
          + (showActions ? '<td class="ops"></td>' : '') + '</tr>';
      });
    }
    list.entries.forEach(e => {
      const icon = e.directory ? '📁' : '📄';
      const sizeCell = e.directory ? esc(t('folder')) : esc(fmtSize(e.size));
      let ops = '';
      if (showActions) {
        if (list.allowRename) ops += '<a onclick="ren(\'' + escJsonName(e.name) + '\')">' + esc(t('rename')) + '</a>';
        if (list.allowDelete) ops += '<a class="del" onclick="del(\'' + escJsonName(e.name) + '\')">' + esc(t('delete')) + '</a>';
      }
      const rowCls = e.directory ? ' class="folder"' : '';
      rows += '<tr' + rowCls + '><td class="name">' + icon + ' <a href="' + link(e.name, e.directory, list.virtualPath, list.sub) + '">' + esc(e.name) + '</a></td>'
        + '<td class="dim">' + sizeCell + '</td><td class="dim">' + esc(e.modified) + '</td>'
        + (showActions ? '<td class="ops">' + ops + '</td>' : '') + '</tr>';
    });
    rows += '</tbody></table>';
    content.innerHTML = rows;
  }

  function renderBrowse(state, list) {
    const app = document.getElementById('app');
    const showActions = list.allowDelete || list.allowRename;
    const hasVdirs = list.vdirs && list.vdirs.length > 0;
    const totalItems = list.entries.length + (hasVdirs ? list.vdirs.length : 0);
    const box = buildAuthBox(state);

    app.innerHTML =
      '<div class="wrap"><div class="head"><h1>' + esc(t('title')) + '</h1>' + box + '</div>'
      + '<div class="crumb" id="crumb">' + buildCrumbs(list) + '</div>'
      + '<div class="card"><div class="toolbar">'
      + '<input type="file" id="fileInput" multiple style="display:none"/>'
      + '<button class="btn primary" id="uploadBtn" ' + (list.allowUpload ? '' : 'disabled') + '>↑ ' + esc(t('upload')) + '</button>'
      + '<button class="btn" id="pickBtn" ' + (list.allowUpload ? '' : 'disabled') + '>' + esc(t('uploadHint')) + '</button>'
      + '<span id="progress"></span><span class="spacer"></span>'
      + '<span class="dim" id="count">' + (totalItems ? totalItems : '') + '</span>'
      + '</div><div id="content"></div></div></div>';

    document.title = t('title');
    document.getElementById('uploadBtn').onclick = () => document.getElementById('fileInput').click();
    document.getElementById('pickBtn').onclick = () => document.getElementById('fileInput').click();
    document.getElementById('fileInput').onchange = (e) => { if (list.allowUpload) uploadFiles(e.target, list); };
    renderRows(list, showActions, hasVdirs);
  }

  function uploadFiles(input, list) {
    const files = input.files; if (!files.length) return;
    const form = new FormData(); for (const f of files) form.append('files', f);
    const xhr = new XMLHttpRequest();
    xhr.open('POST', '/.httpfs-api/upload?dir=' + encodeURIComponent(list.virtualPath) + '&path=' + encodeURIComponent(list.sub));
    xhr.upload.onprogress = (e) => { if (e.lengthComputable) document.getElementById('progress').textContent = t('uploading') + ' ' + Math.round(e.loaded / e.total * 100) + '%'; };
    xhr.onload = () => {
      if (xhr.status === 200) { document.getElementById('progress').textContent = t('uploadSuccess'); setTimeout(() => location.reload(), 400); }
      else { alert(t('operationFailed') + ' ' + xhr.status + ' ' + xhr.responseText); document.getElementById('progress').textContent = ''; }
    };
    xhr.onerror = () => { alert(t('operationFailed') + ' network'); document.getElementById('progress').textContent = ''; };
    xhr.send(form);
    input.value = '';
  }

  function renderLanding(state) {
    const app = document.getElementById('app');
    const box = buildAuthBox(state);
    const has = state.vdirs && state.vdirs.length > 0;
    const body = has
      ? state.vdirs.map(v => '<a class="vdir" href="' + esc(v.href) + '"><div class="name">' + esc(v.path) + '</div><div class="path">' + esc(v.physicalPath || '') + '</div></a>').join('')
      : '<div class="empty">' + esc(t('noDirectories')) + '</div>';
    app.innerHTML =
      '<div class="wrap"><div class="head"><h1>' + esc(t('title')) + '</h1>' + box + '</div>'
      + '<div class="sub">' + esc(t('sharedDirectories')) + '</div>'
      + '<div class="card">' + body + '</div></div>';
    document.title = t('title');
  }

  // ---- 主入口(经 index.html 的 #app 触发) ----
  async function appMain() {
    await loadStrings();
    let state;
    try {
      state = await apiGet('/.httpfs-api/state?path=' + encodeURIComponent(location.pathname));
    } catch (_) { return; } // 401 已跳转
    lang = state.language || lang;
    if (state.current) {
      curList = null;
      try {
        const list = await apiGet('/.httpfs-api/list?dir=' + encodeURIComponent(state.current.virtualPath) + '&path=' + encodeURIComponent(state.current.sub || ''));
        curList = list;
        renderBrowse(state, list);
      } catch (_) { /* 401 已跳转/其余交由 apiGet 抛错 */ }
    } else {
      renderLanding(state);
    }
  }

  // ---- 新建/删除/重命名(供内联 onclick 使用,挂在 window) ----
  window.del = async function (name) {
    if (!curList) return;
    if (!confirm(t('confirmDelete') + ' "' + name + '"')) return;
    try { await apiPost('delete?dir=' + encodeURIComponent(curList.virtualPath), { path: relPath(curList.sub, name) }); location.reload(); }
    catch (e) { alert(t('operationFailed') + ' ' + e.message); }
  };
  window.ren = async function (name) {
    if (!curList) return;
    const nn = prompt(t('promptNewName'), name); if (!nn || nn === name) return;
    try { await apiPost('rename?dir=' + encodeURIComponent(curList.virtualPath), { path: relPath(curList.sub, name), newName: nn }); location.reload(); }
    catch (e) { alert(t('operationFailed') + ' ' + e.message); }
  };

  // ---- 登录页(经 login.html 显式调用) ----
  window.loginInit = async function () {
    await loadStrings();
    let language = 'zh-Hans';
    try { const s = await apiGet('/.httpfs-api/state'); language = s.language || language; } catch (_) { }
    lang = language;
    document.title = t('loginTitle') + ' - ' + t('title');
    document.getElementById('loginTitle').textContent = t('loginTitle');
    document.getElementById('lbUser').textContent = t('username');
    document.getElementById('lbPass').textContent = t('password');
    document.getElementById('btnLogin').textContent = t('login');
    document.getElementById('goHome').textContent = t('home');

    const errBox = document.getElementById('error');
    const params = new URLSearchParams(location.search);
    document.getElementById('return').value = params.get('return') || '/';
    if (params.get('error')) errBox.textContent = t('loginFailed');
    const form = document.getElementById('loginForm');
    form.addEventListener('submit', async (ev) => {
      ev.preventDefault();
      const returnUrl = document.getElementById('return').value || '/';
      try {
        const resp = await fetch('/.httpfs-api/login', {
          method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ username: form.username.value, password: form.password.value, return: returnUrl })
        });
        const j = await resp.json();
        if (j.success) { location.href = j.redirect || returnUrl; }
        else { errBox.textContent = t(j.error || 'loginFailed'); }
      } catch (_) { errBox.textContent = t('loginFailed'); }
    });
  };

  document.addEventListener('DOMContentLoaded', () => {
    if (document.getElementById('app')) appMain();
  });
})();
