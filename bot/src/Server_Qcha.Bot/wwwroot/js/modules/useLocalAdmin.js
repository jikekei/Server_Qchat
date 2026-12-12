import { ref, reactive, computed, nextTick, watch } from '../deps.js';
import { api, page, can, capabilities } from '../api.js';
import { ElMessage, ElMessageBox, ElNotification } from '../deps.js';

// ---- LocalAdmin：本地服务器进程 ----
const local = reactive({
  servers: [], selectedId: '', status: null, lines: [], nextSeq: 0, command: '',
  definitions: [], source: '', configPath: '',
  consoleLevels: [], consoleLevel: 'all', resaving: false,
  autoScroll: true, heartbeatSwitch: false, loading: false, sending: false, truncated: false,
});
const termRef = ref(null);
let localTimer = null;
let consolePoll = null;
const MAX_LOCAL_LINES = 1500;
const consoleTimeFormat = new Intl.DateTimeFormat('zh-CN', {
  hour: 'numeric', minute: 'numeric', second: 'numeric', hour12: false,
});

const localRunning = computed(() => !!(local.status && local.status.running));

watch([termRef, () => local.autoScroll], ([el, autoScroll]) => {
  if (el && autoScroll) el.scrollTop = el.scrollHeight;
}, { flush: 'post' });

function localBase() {
  return '/local/servers/' + encodeURIComponent(local.selectedId);
}

function escapeHtml(value) {
  return String(value == null ? '' : value)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

function syncHeartbeatSwitch() {
  local.heartbeatSwitch = !!(local.status && local.status.heartbeatStatus !== 'disabled');
}

// 控制台显示级别只在这里（选中项变化 / 列表刷新后）同步
function syncConsoleLevel() {
  if (local.status && local.status.consoleLevel) {
    local.consoleLevel = local.status.consoleLevel;
  }
}

async function localSetConsoleLevel(level) {
  try {
    const r = await api(localBase() + '/console-level', {
      method: 'POST', body: JSON.stringify({ level }),
    });
    if (r.success) {
      ElMessage.success(r.response || '已切换');
      if (r.warning) ElMessage.warning(r.warning);
      await pollLocal();
    } else {
      ElMessage.error(r.error || '切换失败');
      syncConsoleLevel();   // 回滚下拉显示
    }
  } catch (e) {
    ElMessage.error(e.message);
    syncConsoleLevel();
  }
}

// ---- 守护进程 (Server_Qcha.Daemon) 状态与管理 ----
const daemon = reactive({
  loading: false,
  online: false,
  status: 'offline',
  pid: null,
  uptimeSeconds: 0,
  memoryWorkingSetMb: 0,
  memoryPrivateMb: 0,
  threadCount: 0,
  serverCount: 0,
  runningServerCount: 0,
  listenUri: '',
  version: '',
  message: '',
});

async function fetchDaemonStatus() {
  try {
    const res = await api('/local/daemon/status');
    if (res) {
      daemon.online = !!res.online;
      daemon.status = res.status || (res.online ? 'running' : 'offline');
      daemon.pid = res.pid;
      daemon.uptimeSeconds = res.uptimeSeconds || 0;
      daemon.memoryWorkingSetMb = res.memoryWorkingSetMb || 0;
      daemon.memoryPrivateMb = res.memoryPrivateMb || 0;
      daemon.threadCount = res.threadCount || 0;
      daemon.serverCount = res.serverCount || 0;
      daemon.runningServerCount = res.runningServerCount || 0;
      daemon.listenUri = res.listenUri || '';
      daemon.version = res.version || '';
      daemon.message = res.message || '';
    }
  } catch (e) {
    daemon.online = false;
    daemon.status = 'offline';
  }
}

async function startDaemon() {
  daemon.loading = true;
  try {
    const r = await api('/local/daemon/start', { method: 'POST' });
    if (r.success) {
      ElMessage.success(r.response || '守护进程已成功拉起');
      await fetchDaemonStatus();
      await refreshLocal();
    } else {
      ElMessage.error(r.error || '拉起守护进程失败');
    }
  } catch (e) {
    ElMessage.error('拉起守护进程异常：' + e.message);
  } finally {
    daemon.loading = false;
  }
}

async function stopDaemon() {
  try {
    await ElMessageBox.confirm(
      '确定要停止 Server_Qcha.Daemon 独立守护进程吗？\n\n【高危警示】：守护进程停止会导致其托管的全部 SCPSL 游戏服务器一并退出，在线玩家将断开连接！',
      '停止守护进程确认',
      {
        confirmButtonText: '确认停止',
        cancelButtonText: '取消',
        type: 'warning',
      }
    );
  } catch {
    return;
  }

  daemon.loading = true;
  try {
    const r = await api('/local/daemon/stop', { method: 'POST' });
    if (r.success) {
      ElMessage.success(r.response || '守护进程已停止');
      await fetchDaemonStatus();
      await refreshLocal();
    } else {
      ElMessage.error(r.error || '停止守护进程失败');
    }
  } catch (e) {
    ElMessage.error('操作失败：' + e.message);
  } finally {
    daemon.loading = false;
  }
}

async function restartDaemon() {
  try {
    await ElMessageBox.confirm(
      '确定要重启 Server_Qcha.Daemon 独立守护进程吗？\n\n【高危警示】：重启守护进程会导致受其托管的游戏服一同关闭并按设置重新拉起，在线玩家可能断开连接！',
      '重启守护进程确认',
      {
        confirmButtonText: '确认重启',
        cancelButtonText: '取消',
        type: 'warning',
      }
    );
  } catch {
    return;
  }

  daemon.loading = true;
  try {
    const r = await api('/local/daemon/restart', { method: 'POST' });
    if (r.success) {
      ElMessage.success(r.response || '守护进程已成功重启');
      await fetchDaemonStatus();
      await refreshLocal();
    } else {
      ElMessage.error(r.error || '重启守护进程失败');
    }
  } catch (e) {
    ElMessage.error('重启守护进程异常：' + e.message);
  } finally {
    daemon.loading = false;
  }
}

// ---- 服务器配置弹窗（增 / 改 / 删） ----
function defaultServerForm() {
  return {
    id: '', name: '', executablePath: '', workingDirectory: '', gamePort: 7777,
    extraArguments: '', autoStart: false,
    enableHeartbeat: true, heartbeatSpanMaxThreshold: 30, heartbeatRestartInSeconds: 11,
    restartOnCrash: true, restartLimit: 4, restartTimeWindowSeconds: 480,
    memoryRestartLimitMb: 2048,
    gracefulStopTimeoutSeconds: 30,
    laToSlBufferSize: 25000, slToLaBufferSize: 200000,
    disableAnsiColors: true, redirectStandardStreams: true,
    consoleLevel: 'all',
    installDirectory: '', betaBranch: '',
  };
}

const serverDialog = reactive({
  visible: false, isEdit: false, loading: false, warning: '',
  discovering: false, candidates: [], hint: '',
  form: defaultServerForm(),
});

// 自动探测 SCPSL.exe：优先本机正在运行的进程，其次 Steam 各库
async function discoverExecutable(autoFill) {
  serverDialog.discovering = true;
  try {
    const r = await api('/local/executables');
    serverDialog.candidates = r.candidates || [];

    if (r.recommended && (autoFill || !serverDialog.form.executablePath)) {
      serverDialog.form.executablePath = r.recommended;
    }

    if (serverDialog.candidates.length) {
      serverDialog.hint = '已找到 ' + serverDialog.candidates.length + ' 个可能的路径' +
        (autoFill && r.recommended ? '，已自动填入' : '') + '，可下拉切换';
    } else {
      const n = (r.steamRoots || []).length;
      serverDialog.hint = '未自动找到 SCPSL.exe，请手动填写完整路径' +
        (n ? '（已扫描 ' + n + ' 个 Steam 库目录）' : '');
    }
  } catch (e) {
    serverDialog.hint = '自动查找失败：' + e.message;
  } finally {
    serverDialog.discovering = false;
  }
}

function openServerDialog(id) {
  serverDialog.warning = '';
  serverDialog.hint = '';
  serverDialog.candidates = [];
  const def = id ? (local.definitions || []).find(d => d.id === id) : null;
  serverDialog.isEdit = !!def;
  serverDialog.form = def ? Object.assign(defaultServerForm(), JSON.parse(JSON.stringify(def)))
                          : defaultServerForm();
  serverDialog.visible = true;

  if (!serverDialog.form.executablePath) {
    discoverExecutable(!serverDialog.isEdit);
  }
}

async function saveServer() {
  const f = serverDialog.form;
  if (!f.name && !f.id) { ElMessage.warning('请填写名称'); return; }
  if (!f.executablePath) { ElMessage.warning('请填写可执行文件路径'); return; }
  if (!f.gamePort) { ElMessage.warning('请填写游戏端口'); return; }

  serverDialog.loading = true;
  try {
    const path = serverDialog.isEdit
      ? '/local/servers/' + encodeURIComponent(local.selectedId)
      : '/local/servers';
    const r = await api(path, {
      method: serverDialog.isEdit ? 'PUT' : 'POST',
      body: JSON.stringify(f),
    });
    ElMessage.success(r.response || '已保存');
    if (r.warning) ElMessage.warning(r.warning);
    serverDialog.visible = false;
    await loadLocalServers();
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    serverDialog.loading = false;
  }
}

async function deleteServer() {
  const def = (local.definitions || []).find(d => d.id === local.selectedId);
  const label = def && def.name ? def.name : local.selectedId;
  try {
    await ElMessageBox.confirm(
      '确定删除服务器「' + label + '」？只会从托管列表移除，不会动游戏文件本身。',
      '删除确认', { type: 'warning' });
  } catch (e) { return; }

  try {
    const r = await api('/local/servers/' + encodeURIComponent(local.selectedId), { method: 'DELETE' });
    ElMessage.success(r.response || '已删除');
    local.selectedId = '';
    await loadLocalServers();
  } catch (e) {
    ElMessage.error(e.message);
  }
}

// ---- LocalAdmin 本地功能（对应官方自带指令 lacfg / resave / help / license） ----
const localConfigDialog = reactive({ visible: false, loading: false, data: null });
const localHelpVisible = ref(false);
const localLicenseVisible = ref(false);

const localCommandMap = [
  { command: 'EXIT', official: 'Stops the server.', panel: '「停止 → 优雅停止」', implemented: true },
  { command: 'RESTART', official: 'Restarts the server.', panel: '「重启」', implemented: true },
  { command: 'FORCERESTART', official: 'Kills and restarts the server.', panel: '「强制重启」', implemented: true },
  { command: 'HBC', official: 'Cancels heartbeat restart countdown.', panel: '「中止重启倒计时」', implemented: true },
  { command: 'HBCTRL', official: 'Controls Heartbeat', panel: '「静默崩溃检测」开关 + 状态看板', implemented: true },
  { command: 'HELP', official: 'Prints all available commands.', panel: '「内置命令说明」（本窗口）', implemented: true },
  { command: 'LACFG', official: 'Prints the current LocalAdmin configuration and the configuration file path.', panel: '「查看配置」', implemented: true },
  { command: 'RESAVE', official: 'Resaves the LocalAdmin configuration file.', panel: '「重写配置文件」', implemented: true },
  { command: 'LICENSE', official: 'Prints LocalAdmin license details.', panel: '「许可与致谢」', implemented: true },
  { command: 'P', official: 'Plugin Manager.', panel: '—', implemented: false },
];

async function runGameHelp() {
  if (!local.selectedId) {
    ElMessage.warning('请先选择一个服务器');
    return;
  }
  if (!localRunning.value) {
    ElMessage.warning('该服务器未在运行，无法执行控制台命令');
    return;
  }
  try {
    const r = await api(localBase() + '/console', {
      method: 'POST', body: JSON.stringify({ command: 'help' }),
    });
    if (r.success) {
      localHelpVisible.value = false;
      ElMessage.success('已下发 help，请查看下方终端输出');
    } else {
      ElMessage.error(r.error || r.response || '下发失败');
    }
  } catch (e) {
    ElMessage.error(e.message);
  }
}

function localLevelLabel(key) {
  const m = (local.consoleLevels || []).find(o => o.key === key);
  return m ? m.label : (key || '-');
}

async function openLocalConfig() {
  localConfigDialog.visible = true;
  localConfigDialog.loading = true;
  try {
    localConfigDialog.data = await api('/local/config');
  } catch (e) {
    ElMessage.error(e.message);
    localConfigDialog.data = null;
  } finally {
    localConfigDialog.loading = false;
  }
}

async function resaveLocalConfig() {
  try {
    await ElMessageBox.confirm(
      '将把当前内存中的服务器定义规范化后写入 localadmin-servers.json。'
      + '若该文件尚不存在，会因此被创建 —— 之后配置来源将变成该文件，'
      + 'appsettings.json 里的 Servers 不再被读取。',
      '重写配置文件',
      { type: 'warning', confirmButtonText: '确定重写', cancelButtonText: '取消' });
  } catch (e) {
    return;
  }

  local.resaving = true;
  try {
    const r = await api('/local/config/resave', { method: 'POST', body: '{}' });
    if (r.success) {
      ElMessage.success(r.response || '已重写');
      await loadLocalServers();
    } else {
      ElMessage.error(r.error || '重写失败');
    }
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    local.resaving = false;
  }
}

// ---- 日志级别 ----
const logSettings = reactive({
  defaultLevel: 'Information',
  categories: [],
  levels: [],
  suggested: [],
  configPath: '',
  note: '',
  loading: false,
  saving: false,
});

async function loadLogSettings() {
  logSettings.loading = true;
  try {
    const r = await api('/logging');
    logSettings.defaultLevel = r.default || 'Information';
    logSettings.categories = (r.categories || []).map(c => ({ category: c.category, level: c.level }));
    logSettings.levels = r.levels || [];
    logSettings.suggested = r.suggestedCategories || [];
    logSettings.configPath = r.configPath || '';
    logSettings.note = r.note || '';
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    logSettings.loading = false;
  }
}

function addLogCategory() {
  logSettings.categories.push({ category: '', level: 'Debug' });
}

async function saveLogSettings() {
  const rows = logSettings.categories.filter(r => (r.category || '').trim().length > 0);
  logSettings.saving = true;
  try {
    const r = await api('/logging', {
      method: 'PUT',
      body: JSON.stringify({
        default: logSettings.defaultLevel,
        categories: rows.map(r => ({ category: r.category.trim(), level: r.level })),
      }),
    });
    ElMessage.success(r.response || '已保存');
    await loadLogSettings();
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    logSettings.saving = false;
  }
}

async function loadLocalServers() {
  local.loading = true;
  try {
    const data = await api('/local/servers');
    local.servers = data.servers || [];
    local.definitions = data.definitions || [];
    local.source = data.source || '';
    local.configPath = data.configPath || '';
    local.consoleLevels = data.consoleLevels || [];

    if (!local.servers.some(s => s.id === local.selectedId)) {
      local.selectedId = local.servers.length ? local.servers[0].id : '';
      resetLocalConsole();
      local.status = null;
    }

    const match = local.servers.find(s => s.id === local.selectedId);
    if (match) {
      local.status = match;
      syncHeartbeatSwitch();
      syncConsoleLevel();
    }
    await fetchDaemonStatus();
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    local.loading = false;
  }
}

async function pollLocal(waitForLines = false) {
  const id = local.selectedId;
  if (page.value !== 'local' || !id || consolePoll) return;

  const request = new AbortController();
  const after = local.nextSeq;
  consolePoll = request;
  try {
    const wait = waitForLines ? '&waitForLines=true' : '';
    const data = await api(localBase() + '/poll?after=' + after + '&limit=500' + wait, {
      cache: 'no-store',
      signal: request.signal,
    });
    if (request.signal.aborted || page.value !== 'local' || id !== local.selectedId) return true;

    local.status = data.status;
    local.truncated = !!data.truncated;
    syncHeartbeatSwitch();

    const match = local.servers.find(s => s.id === id);
    if (match) Object.assign(match, data.status);

    // 守护进程或实例重建后，序号会从头开始。
    if (data.lastSeq < after) {
      resetLocalConsole();
      return true;
    }

    // 接口返回的是过滤前的位置。整批日志被过滤时也要继续读取。
    local.nextSeq = data.nextSeq;
    const list = data.lines || [];
    if (list.length) {
      const el = termRef.value;
      const follow = local.autoScroll && el && el.scrollHeight - el.clientHeight - el.scrollTop <= 2;
      local.lines.push(...list.map(line => ({ ...line, timeText: timeOnly(line.time) })));
      if (local.lines.length > MAX_LOCAL_LINES) {
        local.lines.splice(0, local.lines.length - MAX_LOCAL_LINES);
      }
      if (follow) {
        await nextTick();
        if (termRef.value === el) el.scrollTop = el.scrollHeight;
      }
    }
    return data.nextSeq !== after;
  } catch (e) {
    return request.signal.aborted;
  } finally {
    if (consolePoll === request) consolePoll = null;
  }
}

function cancelConsolePoll() {
  consolePoll?.abort();
  consolePoll = null;
}

function localFollowLatest() {
  local.autoScroll = true;
  const el = termRef.value;
  if (el) el.scrollTop = el.scrollHeight;
}

function resetLocalConsole() {
  cancelConsolePoll();
  local.lines = [];
  local.nextSeq = 0;
  local.truncated = false;
}

function stopLocalPolling() {
  if (localTimer) { clearInterval(localTimer); localTimer = null; }
  cancelConsolePoll();
}

function startLocalPolling() {
  stopLocalPolling();
  const timer = setInterval(fetchDaemonStatus, 2000);
  localTimer = timer;
  loadLocalServers().then(() => followLocalConsole(timer));
}

async function followLocalConsole(timer) {
  while (localTimer === timer && page.value === 'local') {
    const started = performance.now();
    const advanced = await pollLocal(true);
    const delay = (advanced ? 50 : 1000) - (performance.now() - started);
    if (delay > 0)
      await new Promise(resolve => setTimeout(resolve, delay));
  }
}

async function refreshLocal() {
  await loadLocalServers();
  await fetchDaemonStatus();
  await pollLocal();
  ElMessage.success('已刷新');
}

async function onLocalServerChange() {
  resetLocalConsole();
  local.status = null;
  await pollLocal();
  syncConsoleLevel();
}

async function localPost(path, body) {
  try {
    const res = await api(localBase() + path, { method: 'POST', body: JSON.stringify(body || {}) });
    if (res.success) ElMessage.success(res.response || '操作已下发');
    else ElMessage.error(res.error || res.response || '操作失败');
  } catch (e) {
    ElMessage.error(e.message);
  }
}

async function localStart() {
  await localPost('/start', {});
  await pollLocal();
}

async function localStop(mode) {
  const force = mode === 'force';
  const action = force ? '强制结束进程树' : '优雅停止（下发 exit 并等待）';
  const serverName = (local.status && local.status.name) ? local.status.name : '当前服务器';

  try {
    await ElMessageBox.confirm(
      `<div style="line-height:1.7;">
        <p style="font-weight:bold;color:#f56c6c;font-size:15px;margin-bottom:8px;">⚠️ 严重警告：关闭程序将导致服务器直接断开下线！</p>
        <p>确定要对【<b>${escapeHtml(serverName)}</b>】执行「<b>${escapeHtml(action)}</b>」吗？</p>
        <div style="color:#e6a23c;margin-top:8px;background:rgba(230,162,60,0.12);padding:10px;border-radius:6px;border-left:4px solid #e6a23c;">
          <b>【操作后果提示】</b><br/>
          <div style="background:#e53e3e;color:#ffffff;padding:8px 10px;border-radius:4px;font-weight:bold;margin:6px 0;">
            🚨 1. 游戏服务端进程将被立即终止，所有在线玩家将立即全部掉线！
          </div>
          2. 正在进行的游戏对局数据可能无法完整保存；<br/>
          3. 服务器将从在线列表中移除，外部玩家无法再连接。
        </div>
      </div>`,
      '关闭程序高危警告 (第 1 次确认 / 共 2 次)',
      {
        dangerouslyUseHTMLString: true,
        type: 'error',
        confirmButtonText: '我已知晓玩家将全部掉线，下一步',
        cancelButtonText: '取消操作',
        confirmButtonClass: 'el-button--danger'
      }
    );
  } catch (e) { return; }

  try {
    await ElMessageBox.confirm(
      `<div style="line-height:1.7;">
        <p style="font-weight:bold;color:#f56c6c;font-size:15px;margin-bottom:8px;">🚨 最终二次确认：真的要立即关闭服务器吗？</p>
        <p>请再次确认：您即将彻底停止【<b>${escapeHtml(serverName)}</b>】进程！</p>
        <p style="color:#f56c6c;margin-top:6px;font-weight:bold;">
          💥 点击确认后，该服务器将立即停止，所有在线玩家全部掉线！
        </p>
        <p style="color:#909399;font-size:12px;margin-top:6px;">
          （若只是想更换地图或重开对局，请点取消并使用「重启」或游戏内指令）
        </p>
      </div>`,
      '关闭程序最终确认 (第 2 次确认 / 共 2 次)',
      {
        dangerouslyUseHTMLString: true,
        type: 'error',
        confirmButtonText: '确认立即关闭，使全员掉线',
        cancelButtonText: '放弃关闭',
        confirmButtonClass: 'el-button--danger'
      }
    );
  } catch (e) { return; }

  await localPost('/stop', { force });
  await pollLocal();
}

async function localRestart(force) {
  const serverName = (local.status && local.status.name) ? local.status.name : '当前服务器';
  const action = force ? '强制重启（立即杀掉进程树并拉起）' : '平滑重启（下发 exit 等待退出后重新拉起）';
  try {
    await ElMessageBox.confirm(
      `<div style="line-height:1.7;">
        <p style="font-weight:bold;color:#e6a23c;font-size:15px;margin-bottom:8px;">⚠️ 重启警告：重启服务器将导致在线玩家掉线！</p>
        <p>确定要对【<b>${escapeHtml(serverName)}</b>】执行「<b>${escapeHtml(action)}</b>」吗？</p>
        <div style="color:#f56c6c;margin-top:8px;background:rgba(245,108,108,0.1);padding:10px;border-radius:6px;border-left:4px solid #f56c6c;">
          <b>提示：</b>对局将被强制终止，<b>所有正在游玩的玩家将全部断开掉线</b>，直至服务端重新启动完毕。
        </div>
      </div>`,
      '重启服务器确认',
      {
        dangerouslyUseHTMLString: true,
        type: 'warning',
        confirmButtonText: '确认重启（玩家将掉线）',
        cancelButtonText: '取消',
        confirmButtonClass: 'el-button--warning'
      }
    );
  } catch (e) { return; }
  await localPost('/restart', { force: !!force });
  await pollLocal();
}

async function localCancelRestart() {
  await localPost('/cancel-restart', {});
  await pollLocal();
}

async function localToggleHeartbeat(value) {
  await localPost('/heartbeat', { enabled: !!value });
  await pollLocal();
}

async function localClearConsole() {
  const id = local.selectedId;
  try {
    await api(localBase() + '/console/clear', { method: 'POST', body: JSON.stringify({}) });
    if (id === local.selectedId) resetLocalConsole();
    ElMessage.success('控制台已清空');
  } catch (e) {
    ElMessage.error(e.message);
  }
}

async function localSendCommand(command = local.command) {
  if (local.sending || !local.selectedId) return;

  const cmd = command.trim();
  if (!cmd) return;

  local.command = command;
  local.sending = true;
  try {
    const res = await api(localBase() + '/console', {
      method: 'POST',
      body: JSON.stringify({ command: cmd })
    });
    if (res.success) {
      if (local.command === command) local.command = '';
    } else {
      ElMessage.error(res.error || res.response || '下发失败');
    }
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    local.sending = false;
    await pollLocal();
  }
}

// ---- 更新服务器（SteamCMD app_update 996560） ----
const updateDialog = reactive({
  loading: false, submitting: false,
  serverId: '', serverName: '',
  form: { betaBranch: 'public', betaPassword: '', restartAfter: true, validate: true, mode: 'auto' },
  status: null,
  acting: '',
  requestingVersion: false,
});
let updateTimer = null;
const updateLogRef = ref(null);
const updateManagement = reactive({ visible: false, tab: 'single' });
const batchUpdate = reactive({
  loading: false, acting: false, status: null, error: '',
  serverIds: [], mode: 'auto', betaBranch: '', betaPassword: '', validate: false,
});
let batchTimer = null;
const updatePlans = reactive({
  loading: false, saving: '', deleting: '', error: '', data: null,
  forms: {
    daily: { serverIds: [], betaBranch: '', betaPassword: '', dailyAt: '03:00', autoUpdate: false, mode: 'auto', error: '' },
    appointment: { serverIds: [], betaBranch: '', betaPassword: '', updateAt: null, mode: 'auto', error: '' },
  },
});
const UPDATE_PLAN_TABS = [
  { value: 'daily', label: '自动检查', emptyText: '暂无自动检查计划' },
  { value: 'appointment', label: '预约更新', emptyText: '暂无预约更新' },
];
const updateNoticeStorageKey = 'qcha-steam-update-notices';
let noticeTimer = null;
let seenUpdateNotices = {};
try { seenUpdateNotices = JSON.parse(localStorage.getItem(updateNoticeStorageKey) || '{}') || {}; } catch {}

const UPDATE_STATE_TEXT = {
  batchQueued: '等待前序实例完成',
  available: '发现新版本', current: '无需更新',
  idle: '尚未更新', queued: '排队中（等待 SteamCMD 空闲）',
  staging: '正在准备暂存目录（服务器照常运行）',
  updating: '正在通过 SteamCMD 下载 / 校验文件',
  pending: '等待回合结束后更新',
  applying: '正在切换到新版本', stopping: '正在停止服务器', starting: '正在启动服务器',
  verifying: '启动检查中', rollingback: '正在回滚',
  succeeded: '更新成功', failed: '更新失败', canceled: '已取消', rolledback: '新版本启动失败，已回滚',
};

function showUpdateNotices(schedules) {
  const pending = [];
  const seen = {};
  for (const schedule of schedules) {
    if (seenUpdateNotices[schedule.id]) seen[schedule.id] = seenUpdateNotices[schedule.id];
    if (!schedule.dailyAt || schedule.autoUpdate || !schedule.lastRunAt || seen[schedule.id] === schedule.lastRunAt) continue;
    const updates = schedule.results?.filter(item => item.state === 'available') || [];
    if (!updates.length) continue;
    pending.push(...updates.map(item => item.name + '：' + item.message));
    seen[schedule.id] = schedule.lastRunAt;
  }
  seenUpdateNotices = seen;
  if (!pending.length) return;
  try { localStorage.setItem(updateNoticeStorageKey, JSON.stringify(seen)); } catch {}
  ElNotification({ title: 'SteamCMD 发现服务器更新', message: pending.join('；'), type: 'warning', duration: 0 });
}

async function loadUpdatePlans(quiet = false) {
  if (updatePlans.loading) return;
  updatePlans.loading = true;
  try {
    const result = await api('/local/update-schedules');
    if (!can('server.control')) return;
    updatePlans.data = result;
    updatePlans.error = '';
    showUpdateNotices(result.schedules);
  } catch (error) {
    if (!quiet || (updateManagement.visible && UPDATE_PLAN_TABS.some(tab => tab.value === updateManagement.tab)))
      updatePlans.error = error.message;
  } finally {
    updatePlans.loading = false;
  }
}

watch(() => capabilities.localAdmin && can('server.control'), enabled => {
  clearInterval(noticeTimer);
  noticeTimer = null;
  if (!enabled) {
    updatePlans.data = null;
    return;
  }
  loadUpdatePlans(true);
  noticeTimer = setInterval(() => loadUpdatePlans(true), 15000);
}, { immediate: true });

async function onUpdateManagementTab(tab) {
  if (tab === 'single') {
    if (updateDialog.loading) return;
    if (updateDialog.status) await fetchUpdateStatus();
    else await loadSingleUpdate();
  } else if (tab === 'batch') {
    batchUpdate.loading = !batchUpdate.status;
    try { await loadBatchStatus(); } finally { batchUpdate.loading = false; }
  } else {
    await loadUpdatePlans();
  }
}

function branchError(form) {
  const status = updateDialog.status;
  const locked = name => status?.branches?.some(b => b.name.toLowerCase() === name?.toLowerCase() && b.passwordRequired);
  if (!form.betaBranch && form.serverIds?.some(id => locked(status?.defaultBranches?.[id])))
    return '所选服务器的默认分支需要密码，请明确选择该分支并输入密码';
  if (locked(form.betaBranch) && !form.betaPassword.trim()) return '请输入分支密码';
  return '';
}

async function saveUpdatePlan(kind) {
  const form = updatePlans.forms[kind];
  if (!form || updatePlans.saving || !form.serverIds.length) return;
  const daily = kind === 'daily';
  const appointment = form.updateAt;
  form.error = branchError(form);
  if (form.error) return;
  if (daily && !form.dailyAt) {
    form.error = '请选择每日检查时间';
    return;
  }
  if (!daily && (!appointment || !(appointment.getTime() > Date.now()))) {
    form.error = '请选择晚于当前时间的预约时间';
    return;
  }
  const autoUpdate = !daily || form.autoUpdate;
  updatePlans.saving = kind;
  try {
    if (autoUpdate && form.mode === 'now') {
      try {
        await ElMessageBox.confirm('发现新版时会在下载后逐台立即重启，在线玩家将断开。', '确认立即切换', { type: 'warning' });
      } catch { return; }
    }
    await api('/local/update-schedules', {
      method: 'POST',
      body: JSON.stringify({
        serverIds: form.serverIds,
        dailyAt: daily ? form.dailyAt : null,
        updateAt: daily ? null : appointment.toISOString(),
        autoUpdate,
        betaBranch: form.betaBranch || null,
        betaPassword: form.betaPassword || null,
        mode: form.mode,
      }),
    });
    form.betaPassword = '';
    ElMessage.success('更新计划已保存');
    await loadUpdatePlans();
  } catch (error) {
    form.error = error.message;
  } finally {
    updatePlans.saving = '';
  }
}

async function removeUpdatePlan(id) {
  if (updatePlans.deleting) return;
  updatePlans.deleting = id;
  try {
    await api('/local/update-schedules/' + encodeURIComponent(id), { method: 'DELETE' });
    await loadUpdatePlans();
  } catch (error) {
    updatePlans.error = error.message;
  } finally {
    updatePlans.deleting = '';
  }
}

function stopBatchPolling() {
  clearTimeout(batchTimer);
  batchTimer = null;
}

function scheduleBatchPolling() {
  stopBatchPolling();
  if (updateManagement.visible && batchUpdate.status?.active)
    batchTimer = setTimeout(loadBatchStatus, 1500);
}

async function loadBatchStatus() {
  try {
    const status = await api('/local/update-batch');
    if (!batchUpdate.acting) batchUpdate.status = status;
    batchUpdate.error = '';
  } catch (error) {
    batchUpdate.error = error.message;
  } finally {
    scheduleBatchPolling();
  }
}

async function openUpdateManagement() {
  stopBatchPolling();
  updateManagement.tab = 'single';
  updateManagement.visible = true;
  batchUpdate.status = null;
  batchUpdate.error = '';
  batchUpdate.serverIds = local.selectedId ? [local.selectedId] : [];
  for (const form of Object.values(updatePlans.forms)) {
    form.serverIds = [...batchUpdate.serverIds];
    form.error = '';
  }
  await loadSingleUpdate();
}

function closeUpdateManagement() {
  for (const form of [updateDialog.form, batchUpdate, ...Object.values(updatePlans.forms)])
    form.betaPassword = '';
  stopBatchPolling();
  if (!updateActive.value) stopUpdatePolling();
}

async function submitBatchUpdate() {
  if (batchUpdate.acting || batchUpdate.loading || !batchUpdate.serverIds.length || batchUpdate.status?.active) return;
  batchUpdate.error = branchError(batchUpdate);
  if (batchUpdate.error) return;
  batchUpdate.acting = true;
  try {
    if (batchUpdate.mode === 'now') {
      try {
        await ElMessageBox.confirm('下载完成后会逐台立即重启，在线玩家将断开。', '确认立即更新', { type: 'warning' });
      } catch { return; }
    }
    const result = await api('/local/update-batch', {
      method: 'POST',
      body: JSON.stringify({
        serverIds: batchUpdate.serverIds,
        update: { mode: batchUpdate.mode, betaBranch: batchUpdate.betaBranch || null,
          betaPassword: batchUpdate.betaPassword || null, validate: batchUpdate.validate },
      }),
    });
    batchUpdate.betaPassword = '';
    batchUpdate.status = result.status;
    batchUpdate.error = '';
    scheduleBatchPolling();
  } catch (error) {
    batchUpdate.error = error.message;
  } finally {
    batchUpdate.acting = false;
  }
}

async function cancelQueuedUpdates() {
  if (batchUpdate.acting || !batchUpdate.status?.active) return;
  batchUpdate.acting = true;
  try {
    const result = await api('/local/update-batch/' + encodeURIComponent(batchUpdate.status.id) + '/cancel', { method: 'POST' });
    batchUpdate.status = result.status;
    batchUpdate.error = '';
    scheduleBatchPolling();
  } catch (error) {
    batchUpdate.error = error.message;
  } finally {
    batchUpdate.acting = false;
  }
}

const UPDATE_MODE_OPTIONS = [
  { value: 'auto', label: '自动（推荐）', desc: '运行中：先在暂存目录下载，等当前回合结束再切换；服务器空闲（没有玩家）或已停止时立即切换' },
  { value: 'roundEnd', label: '回合结束后', desc: '运行中一律等当前回合结束（restartnextround）再切换，即使服务器空闲' },
  { value: 'now', label: '立即', desc: '下载完成后马上停止服务器并切换，在线玩家会掉线' },
];

const UPDATE_TRIGGER_TEXT = {
  roundRestart: '回合结束', idle: '服务器空闲', timeout: '等待超时', forceNow: '手动立即更新',
  exit: '游戏进程退出', userStopped: '服务器被手动停止', stopped: '服务器未运行', cancel: '已取消',
};

function updateTriggerText(reason) {
  return UPDATE_TRIGGER_TEXT[reason] || reason || '-';
}

function updateStateText(state) {
  return UPDATE_STATE_TEXT[state] || state || '-';
}

function updateStateType(state) {
  if (state === 'succeeded') return 'success';
  if (state === 'failed' || state === 'rolledback') return 'danger';
  if (state === 'idle' || state === 'canceled' || !state) return 'info';
  if (state === 'pending') return 'primary';
  return 'warning';
}

function updateLineColor(level) {
  if (level === 'error') return '#e74c3c';
  if (level === 'warn') return '#f1c40f';
  if (level === 'steam') return '#bdc3c7';
  return '#22d3ee';
}

const updateActive = computed(() => !!(updateDialog.status && updateDialog.status.active));
const localUpdating = computed(() => !!(local.status && local.status.updating));

function stopUpdatePolling() {
  if (updateTimer) { clearInterval(updateTimer); updateTimer = null; }
}

async function fetchUpdateStatus() {
  if (!updateDialog.serverId) return;
  const id = updateDialog.serverId;
  try {
    const st = await api('/local/servers/' + encodeURIComponent(id) + '/update');
    if (id !== updateDialog.serverId) return;
    const prevCount = updateDialog.status && updateDialog.status.lines ? updateDialog.status.lines.length : 0;
    const wasActive = updateActive.value;
    updateDialog.status = st;
    if ((st.lines || []).length !== prevCount) {
      await nextTick();
      const el = updateLogRef.value;
      if (el) el.scrollTop = el.scrollHeight;
    }
    if (!st.active && !st.version?.checking) stopUpdatePolling();
    else if (!updateTimer) startUpdatePolling();
    if (wasActive && !st.active) {
      if (st.state === 'succeeded') ElMessage.success(st.message || '更新成功');
      else if (st.state === 'failed' || st.state === 'rolledback') ElMessage.error(st.error || '更新失败');
      else if (st.state === 'canceled') ElMessage.info(st.message || '更新已取消');
      await pollLocal();
    }
  } catch (e) {
    // 轮询失败静默处理
  }
}

function startUpdatePolling() {
  stopUpdatePolling();
  updateTimer = setInterval(() => {
    if (!updateManagement.visible && !updateActive.value) { stopUpdatePolling(); return; }
    fetchUpdateStatus();
  }, 1500);
}

const updateVersionBranch = computed(() => updateDialog.form.betaBranch.trim() || 'public');
const updateVersion = computed(() => {
  const version = updateDialog.status?.version;
  const name = updateVersionBranch.value.toLowerCase();
  if (version?.branch.toLowerCase() === name) return version;
  const branch = updateDialog.status?.branches?.find(b => b.name.toLowerCase() === name);
  return branch ? { latestBuildId: branch.buildId } : null;
});

async function checkUpdateVersion() {
  if (!updateDialog.serverId || updateDialog.requestingVersion || updateDialog.status?.version?.checking) return;
  const id = updateDialog.serverId;
  updateDialog.requestingVersion = true;
  try {
    const status = await api('/local/servers/' + encodeURIComponent(id)
      + '/update?checkBranch=' + encodeURIComponent(updateVersionBranch.value));
    if (id === updateDialog.serverId && updateManagement.visible) {
      updateDialog.status = status;
      if (status.active || status.version?.checking) startUpdatePolling();
    }
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    updateDialog.requestingVersion = false;
  }
}

async function loadSingleUpdate() {
  if (!local.selectedId) { ElMessage.warning('请先选择一个服务器'); return; }
  const id = local.selectedId;
  updateDialog.serverId = id;
  updateDialog.serverName = (local.status && local.status.name) ? local.status.name : local.selectedId;
  updateDialog.status = null;
  updateDialog.loading = true;
  try {
    const st = await api('/local/servers/' + encodeURIComponent(id) + '/update');
    if (id !== updateDialog.serverId || !updateManagement.visible) return;
    updateDialog.status = st;
    const branch = (st.active && st.betaBranch) || st.defaultBetaBranch;
    updateDialog.form.betaBranch = branch || 'public';
    if (!st.active) {
      updateDialog.form.restartAfter = localRunning.value;
      updateDialog.form.validate = !st.sharedInstallServers?.length && st.validate !== false;
      updateDialog.form.mode = st.defaultMode || 'auto';
    }
    if (st.active || st.version?.checking) startUpdatePolling();
    if (!st.version?.checking && !st.steamCmdError) void checkUpdateVersion();
  } catch (e) {
    ElMessage.error(e.message);
  } finally {
    updateDialog.loading = false;
  }
}

function modeConfirmText(mode) {
  if (mode === 'now') {
    return '<b>⚠️ 服务器正在运行：</b>下载完成后会<b>立即</b>停止服务器并切换版本，<b>所有在线玩家将掉线</b>，随后自动启动新版本。';
  }
  if (mode === 'roundEnd') {
    return '<b>服务器正在运行：</b>下载期间服务器照常运行；下载完成后会等待<b>当前回合结束</b>（restartnextround）再切换并重启，'
      + `最长等待 ${updateDialog.status ? updateDialog.status.pendingTimeoutMinutes : 60} 分钟，超时后立即切换。等待期间可以「立即更新」或「取消更新」。`;
  }
  return '<b>服务器正在运行：</b>下载期间服务器照常运行；下载完成后若服务器空闲（没有玩家）则立即切换，'
    + `否则等待<b>当前回合结束</b>再切换并重启（最长 ${updateDialog.status ? updateDialog.status.pendingTimeoutMinutes : 60} 分钟）。`;
}

async function updateAction(action) {
  const id = updateDialog.serverId;
  if (!id) return;
  const confirmText = {
    cancel: ['确定取消本次更新吗？已下载的暂存文件会被删除，服务器继续以当前版本运行。', '取消更新'],
    'apply-now': ['确定不再等待回合结束、立即切换到新版本吗？服务器会马上重启，<b>所有在线玩家将掉线</b>。', '立即更新'],
    rollback: ['确定回滚到上一版本吗？当前版本与回滚目录互换；服务器正在运行时会重启，<b>在线玩家将掉线</b>。', '回滚到上一版本'],
  }[action];
  if (!confirmText) return;
  try {
    await ElMessageBox.confirm(confirmText[0], confirmText[1], {
      dangerouslyUseHTMLString: true, type: 'warning',
      confirmButtonText: confirmText[1], cancelButtonText: '返回',
    });
  } catch (e) { return; }

  updateDialog.acting = action;
  try {
    const r = await api('/local/servers/' + encodeURIComponent(id) + '/update/' + action, { method: 'POST' });
    if (r.status) updateDialog.status = r.status;
    ElMessage.success(r.response || '已提交');
    startUpdatePolling();
    await fetchUpdateStatus();
    await pollLocal();
  } catch (e) {
    ElMessage.error(e.message);
    await fetchUpdateStatus();
  } finally {
    updateDialog.acting = '';
  }
}

async function submitUpdate() {
  const error = branchError(updateDialog.form);
  if (error) { ElMessage.error(error); return; }
  const name = updateDialog.serverName;
  const branch = (updateDialog.form.betaBranch || '').trim();
  const running = localRunning.value && local.selectedId === updateDialog.serverId;
  try {
    await ElMessageBox.confirm(
      `<div style="line-height:1.7;">
        <p>确定要通过 SteamCMD 更新【<b>${escapeHtml(name)}</b>】吗？</p>
        <p>分支：<b>${escapeHtml(branch || 'public（正式版）')}</b>${updateDialog.form.validate ? '，校验全部文件' : ''}</p>
        ${running ? `<div style="color:#f56c6c;margin-top:8px;background:rgba(245,108,108,0.1);padding:10px;border-radius:6px;border-left:4px solid #f56c6c;">
          ${modeConfirmText(updateDialog.form.mode)}
        </div>` : ''}
        <p style="color:#909399;font-size:12px;margin-top:6px;">新版本先下载到暂存目录，旧版本保留为回滚目录；新版本启动失败会自动回滚。
        更新期间无法手动启动、重启或修改该服务器配置；日志会实时显示在下方与控制台中。</p>
      </div>`,
      '更新服务器确认',
      {
        dangerouslyUseHTMLString: true,
        type: 'warning',
        confirmButtonText: running && updateDialog.form.mode === 'now' ? '确认停止并更新' : '开始更新',
        cancelButtonText: '取消',
      }
    );
  } catch (e) { return; }

  updateDialog.submitting = true;
  try {
    const r = await api('/local/servers/' + encodeURIComponent(updateDialog.serverId) + '/update', {
      method: 'POST',
      body: JSON.stringify({
        betaBranch: branch,
        betaPassword: updateDialog.form.betaPassword || null,
        restartAfter: !!updateDialog.form.restartAfter,
        validate: !!updateDialog.form.validate,
        mode: updateDialog.form.mode || 'auto',
      }),
    });
    if (r.status) updateDialog.status = r.status;
    updateDialog.form.betaPassword = '';
    ElMessage.success(r.response || '已开始更新');
    startUpdatePolling();
    await fetchUpdateStatus();
    await pollLocal();
  } catch (e) {
    ElMessage.error(e.message);
    await fetchUpdateStatus();
  } finally {
    updateDialog.submitting = false;
  }
}

function localStatusText(s) {
  if (!s) return '未知';
  if (s.updating) return '更新中';
  if (s.running) return '运行中';
  if (s.restartBudgetExhausted) return '已停止（重启限流）';
  return '已停止';
}

function localStatusType(s) {
  if (!s) return 'info';
  if (s.updating) return 'warning';
  if (s.running) return 'success';
  if (s.restartBudgetExhausted) return 'danger';
  return 'info';
}

function heartbeatText(s) {
  if (!s) return '-';
  if (!s.heartbeatEnabled) return '未启用（启动未带 -heartbeat）';
  if (s.heartbeatStatus === 'active') return '监控中';
  if (s.heartbeatStatus === 'awaiting') return '等待首个心跳';
  return '已关闭';
}

function lastHeartbeatText(s) {
  if (!s || !s.lastHeartbeatAt) return '-';
  const d = new Date(s.lastHeartbeatAt);
  if (isNaN(d.getTime())) return '-';
  const diff = Math.max(0, Math.round((Date.now() - d.getTime()) / 1000));
  return diff + ' 秒前';
}

function formatUptime(seconds) {
  const total = Math.floor(seconds || 0);
  if (total <= 0) return '-';
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  if (h > 0) return h + ' 时 ' + m + ' 分 ' + s + ' 秒';
  if (m > 0) return m + ' 分 ' + s + ' 秒';
  return s + ' 秒';
}

function timeOnly(v) {
  if (!v) return '';
  const d = new Date(v);
  return isNaN(d.getTime()) ? '' : consoleTimeFormat.format(d);
}

function lineLabel(kind) {
  switch (kind) {
    case 'input': return '命令';
    case 'system': return '面板';
    case 'stdout': return '输出';
    case 'stderr': return '错误';
    case 'control': return '控制';
    default: return '';
  }
}

export function useLocalAdmin() {
  return {
    local,
    termRef,
    localRunning,
    loadLocalServers,
    pollLocal,
    stopLocalPolling,
    startLocalPolling,
    refreshLocal,
    onLocalServerChange,
    localStart,
    localStop,
    localRestart,
    localCancelRestart,
    localToggleHeartbeat,
    localFollowLatest,
    localClearConsole,
    localSendCommand,
    localSetConsoleLevel,
    serverDialog,
    openServerDialog,
    saveServer,
    deleteServer,
    discoverExecutable,
    logSettings,
    loadLogSettings,
    saveLogSettings,
    addLogCategory,
    localConfigDialog,
    openLocalConfig,
    resaveLocalConfig,
    localHelpVisible,
    localLicenseVisible,
    localCommandMap,
    localLevelLabel,
    runGameHelp,
    localStatusText,
    localStatusType,
    heartbeatText,
    lastHeartbeatText,
    formatUptime,
    timeOnly,
    lineLabel,
    updateDialog,
    updateManagement,
    batchUpdate,
    updatePlans,
    onUpdateManagementTab,
    loadUpdatePlans,
    saveUpdatePlan,
    removeUpdatePlan,
    openUpdateManagement,
    closeUpdateManagement,
    UPDATE_PLAN_TABS,
    submitBatchUpdate,
    cancelQueuedUpdates,
    updateLogRef,
    updateActive,
    localUpdating,
    submitUpdate,
    updateAction,
    updateTriggerText,
    UPDATE_MODE_OPTIONS,
    fetchUpdateStatus,
    checkUpdateVersion,
    updateVersion,
    updateVersionBranch,
    updateStateText,
    updateStateType,
    updateLineColor,
    daemon,
    fetchDaemonStatus,
    startDaemon,
    stopDaemon,
    restartDaemon,
  };
}
