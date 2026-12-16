import { ref, computed, onMounted, onUnmounted, ElMessage, ElMessageBox } from '../deps.js';
import { api, can, fmtTime } from '../api.js';

export const SystemUpdates = {
  template: `
    <el-badge v-if="allowed" :is-dot="available" style="margin-right:6px">
      <button class="header-action-btn" @click="visible=true; load()">系统更新</button>
    </el-badge>
    <el-dialog v-model="visible" append-to-body title="系统更新" width="min(720px,94vw)">
      <div style="display:flex;gap:12px;flex-wrap:wrap;align-items:center;margin-bottom:12px">
        <el-radio-group :model-value="data.beta" :disabled="busy" @change="value=>load(value)">
          <el-radio-button :value="false">正式版</el-radio-button>
          <el-radio-button :value="true">含 Beta</el-radio-button>
        </el-radio-group>
        <el-button :loading="checking" :disabled="busy" @click="load(data.beta)">检查更新</el-button>
        <el-link v-if="data.tag" target="_blank" type="primary" :href="'https://github.com/jikekei/Server_Qchat/releases/tag/'+data.tag">{{ data.tag }} 发布说明 ↗</el-link>
      </div>
      <p class="muted">每 6 小时自动检查，手动安装 · 上次成功检查 {{ fmtTime(data.checkedAt) }}</p>
      <el-alert v-if="error || data.error" type="warning" :title="error || data.error" :closable="false" />
      <el-alert v-if="data.connected===false" type="warning" title="守护端不可用或版本过旧，仅显示面板信息" :closable="false" />
      <el-alert v-if="data.embedded" type="info" title="内嵌模式下请在维护窗口更新面板" :closable="false" />
      <div v-for="item in components" :key="item.id" style="display:flex;align-items:center;gap:10px;flex-wrap:wrap;padding:14px 0;border-bottom:1px solid var(--el-border-color-lighter)">
        <strong style="min-width:120px">{{item.name}}</strong>
        <span style="flex:1">{{item.version || '未连接'}} <span v-if="item.update"> → {{data.tag}}</span></span>
        <span>{{ item.update ? (data.rollback ? '待切换' : '待更新') : data.tag && item.version ? (data.tag === 'v'+item.version ? '已是目标版本' : '无需更新') : '待检查' }}</span>
      </div>
      <p v-if="!data.embedded" class="muted">守护进程 Host · {{data.host || '版本未知'}}{{data.hostRequired ? ' · 需手动更新' : ''}}</p>
      <template v-if="data.webAvailable || data.daemonAvailable || data.hostRequired || data.rollback">
        <template v-if="data.manual">
          <el-alert type="warning" :closable="false" :title="(data.rollback ? '切回正式版需手动回退。' : '') + '请备份配置和数据，维护时停服，将完整包解压至新目录并迁移配置和数据（排除 data/system-updates）。在线玩家会断开。'" />
          <el-link type="primary" :href="data.packageUrl">{{data.rollback ? '下载正式版并手动回退' : '下载完整发布包'}} · {{data.tag}}</el-link>
        </template>
        <el-button v-else type="primary" :disabled="busy" @click="install('system')">
          {{data.rollback ? '切回正式版' : data.webAvailable && data.daemonAvailable ? '一起更新守护进程和面板' : data.webAvailable ? '更新 Web 运维面板' : '更新守护管理进程'}}
        </el-button>
      </template>
      <div style="display:flex;align-items:center;justify-content:space-between;margin-top:20px">
        <strong>LabAPI 插件</strong>
        <el-button type="primary" plain :disabled="busy || !chosen.length" @click="install('plugin')">更新选中项 ({{chosen.length}})</el-button>
      </div>
      <p class="muted">共享插件只更新一次，请先停止所有共用服务器。按端口安装的游戏服将在空服或回合结束时重启，超时遵循 SteamCMD 更新设置。</p>
      <el-checkbox-group v-model="selected">
        <div v-for="p in data.plugins" :key="p.id" class="plugin-update-row">
          <el-checkbox :value="p.id" :disabled="!selectable(p) || busy">{{p.name}}</el-checkbox>
          <span>{{p.current}} {{p.available ? ' → '+p.target : p.target && p.current ? ' · 无需更新' : p.current ? ' · 暂无匹配包' : ''}}</span>
          <el-button v-if="p.state==='pending'" link type="danger" @click="cancel(p.id)">取消等待</el-button>
          <div v-if="p.error || p.state" class="plugin-update-detail">{{p.error || p.detail || states[p.state] || p.state}}</div>
        </div>
      </el-checkbox-group>
      <p v-if="!data.plugins?.length" class="muted">暂无可检测的托管实例</p>
      <p v-if="data.message">{{data.message}}</p>
      <p v-if="data.hostMessage">{{data.hostMessage}}</p>
    </el-dialog>`,
  setup() {
    const allowed = computed(() => ['servers.view','broadcast.send','players.kick','players.ban','round.control','server.control','audit.view','logging.manage','bot.manage','database.manage'].every(can));
    const visible = ref(false), data = ref({}), error = ref(''), selected = ref([]), checking = ref(false);
    const states = { queued:'已排队', pending:'等待空服或回合结束', applying:'正在替换文件', verifying:'正在检查启动状态' };
    const selectable = p => p.available && !p.error && !states[p.state];
    const chosen = computed(() => (data.value.plugins || []).filter(p => selectable(p) && selected.value.includes(p.id)).map(p => p.id));
    const busy = computed(() => checking.value || data.value.busy);
    const components = computed(() => [
      {id:'web', name:'Web 运维面板', version:data.value.current, update:data.value.webAvailable, disabled:data.value.embedded},
      ...data.value.embedded ? [] : [{id:'daemon', name:'守护管理进程', version:data.value.daemon, update:data.value.daemonAvailable}]
    ]);
    const available = computed(() => data.value.hostRequired || data.value.rollback || components.value.some(c=>c.update) || data.value.plugins?.some(p=>p.available));
    let timer;
    async function load(beta) {
      if (!allowed.value || checking.value) return;
      checking.value = true;
      try {
        data.value = typeof beta === 'boolean'
          ? await api('/local/system-updates/check?beta='+beta, {method:'POST'})
          : await api('/local/system-updates');
        error.value = '';
      } catch(e) { error.value=e.message; }
      finally { checking.value=false; }
    }
    async function cancel(id) {
      try {
        await api('/local/servers/'+encodeURIComponent(id)+'/update/cancel',{method:'POST'});
        await load();
      } catch(e) { ElMessage.error(e.message); }
    }
    async function install(component) {
      const prompt = {
        system: (data.value.rollback ? '将切回正式版，请先备份配置和数据。' : '') + (data.value.daemonAvailable ? '先更新并验证守护管理进程。' : '') +
          (data.value.webAvailable ? '面板切换会短暂中断 Web 和 QQ 连接，请稍后刷新并重新登录。' : '') + '游戏服继续运行。',
        plugin: data.value.plugins?.some(p=>p.global && chosen.value.includes(p.id)) ? '请确认所有共用此插件的服务器（包括未托管的服务器）均已停止。将替换一次共享插件和依赖。选中的独立服按各自的重启策略更新。' :
          '将更新选中的 LabAPI 插件。运行中的实例需要重启，超时切换可能使玩家掉线。'
      };
      const request = {component,tag:data.value.tag,serverIds:component==='plugin'?chosen.value:[]};
      try { await ElMessageBox.confirm(prompt[component], '确认更新', {type:'warning'}); } catch { return; }
      try {
        await api('/local/system-updates/install',{method:'POST',body:JSON.stringify(request)});
        ElMessage.success('更新任务已提交');
        selected.value=[];
        await load();
      } catch(e) { ElMessage.error(e.message); }
    }
    onMounted(()=>{ load(); timer=setInterval(()=>{ if (visible.value || data.value.busy || (!data.value.checkedAt && !data.value.error && !error.value)) load(); },4000); });
    const slow=setInterval(()=>load(), 600000);
    onUnmounted(()=>{ clearInterval(timer);clearInterval(slow); });
    return {allowed,visible,data,error,checking,selected,states,selectable,chosen,busy,components,available,load,install,cancel,fmtTime};
  }
};
