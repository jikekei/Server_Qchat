import { useServers } from '../modules/useServers.js';
import { useAccounts } from '../modules/useAccounts.js';
import { useLocalAdmin } from '../modules/useLocalAdmin.js';
import { useDatabase } from '../modules/useDatabase.js';
import { useBot } from '../modules/useBot.js';
import { can, fmtTime, meta, randomPassword } from '../api.js';

export const AppDialogs = {
  name: 'AppDialogs',
  components: {
    SteamBranchPicker: {
      props: ['form', 'inherit', 'scheduled'],
      setup() {
        const { updateDialog, checkUpdateVersion } = useLocalAdmin();
        return { updateDialog, checkUpdateVersion };
      },
      computed: {
        branches() { return this.updateDialog.status?.branches || []; },
        selected() { return this.branches.find(b => b.name.toLowerCase() === this.form.betaBranch.toLowerCase()); },
        checking() { return this.updateDialog.requestingVersion || this.updateDialog.status?.version?.checking; },
      },
      template: `
        <el-form-item label="更新分支">
          <div style="width:100%">
            <div style="display:flex;gap:8px">
              <el-select v-model="form.betaBranch" filterable allow-create default-first-option
                         placeholder="选择或输入分支名" style="flex:1" @change="form.betaPassword = ''">
                <el-option v-if="inherit" label="沿用各服默认分支" value="" />
                <el-option label="public（正式版）" value="public" />
                <el-option v-for="b in branches.filter(item => item.name !== 'public')" :key="b.name"
                           :label="b.name + (b.passwordRequired ? '（需要密码）' : '')" :value="b.name" />
              </el-select>
              <el-button :loading="checking" @click="checkUpdateVersion">刷新分支</el-button>
            </div>
            <div v-if="!checking && !branches.length" class="muted">未获取到 Steam 分支，可手动输入或刷新</div>
            <template v-if="form.betaBranch && form.betaBranch !== 'public' && (!selected || selected.passwordRequired)">
              <el-input v-model="form.betaPassword" type="password" show-password autocomplete="new-password"
                        :placeholder="selected ? '请输入分支密码（必填）' : '分支密码（如有）'" style="margin-top:8px" />
              <div v-if="scheduled" class="muted">分支密码会保存在托管端的本地计划文件中。</div>
            </template>
            <div v-if="scheduled && form.betaBranch" class="muted">指定分支后按该分支的构建号同步，可能切换到较低版本。</div>
          </div>
        </el-form-item>`,
    },
  },
  template: `
  <div>
  <!-- ==================== 玩家列表 ==================== -->
  <el-dialog v-model="playersDialog.visible" :title="playersDialog.title" width="640px">
    <div class="toolbar">
      <el-button size="small" :loading="playersDialog.loading" @click="reloadPlayers">刷新</el-button>
      <span class="muted">共 {{ playersDialog.players.length }} 名玩家</span>
    </div>
    <el-table :data="playersDialog.players" border stripe max-height="380">
      <el-table-column prop="id" label="游戏内 ID" width="110"></el-table-column>
      <el-table-column prop="name" label="昵称"></el-table-column>
      <el-table-column label="操作" width="150">
        <template #default="{ row }">
          <el-button link size="small" v-if="can('players.kick')" @click="openPunish('kick', row)">踢出</el-button>
          <el-button link size="small" type="danger" v-if="can('players.ban')" @click="openPunish('ban', row)">封禁</el-button>
        </template>
      </el-table-column>
    </el-table>
    <el-alert
      v-if="!can('players.kick') && !can('players.ban')"
      type="info" :closable="false" show-icon
      title="当前账号没有踢出/封禁权限" style="margin-top:12px"></el-alert>
  </el-dialog>

  <!-- ==================== 服务器详情 ==================== -->
  <el-dialog v-model="infoDialog.visible" :title="infoDialog.title" width="620px">
    <div class="pre-box"><div class="mono">{{ infoDialog.text || '（无返回）' }}</div></div>
  </el-dialog>

  <!-- ==================== 广播 ==================== -->
  <el-dialog v-model="broadcastDialog.visible" :title="broadcastDialog.title" width="520px">
    <el-form label-width="70px">
      <el-form-item label="内容">
        <el-input v-model="broadcastDialog.message" type="textarea" :rows="4" maxlength="200" show-word-limit
                  placeholder="将显示在所有玩家屏幕上（15 秒）"></el-input>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="broadcastDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="broadcastDialog.loading" @click="submitBroadcast">发送</el-button>
    </template>
  </el-dialog>

  <!-- ==================== QQ 机器人测试消息 ==================== -->
  <el-dialog v-model="testDialog.visible" title="发送 QQ 测试消息" width="520px">
    <el-form label-width="90px">
      <el-form-item label="目标类型">
        <el-radio-group v-model="testDialog.isGroup">
          <el-radio :value="true">群聊</el-radio>
          <el-radio :value="false">私聊（好友）</el-radio>
        </el-radio-group>
      </el-form-item>
      <el-form-item label="目标群" v-if="testDialog.isGroup">
        <el-select v-model="testDialog.targetId" filterable allow-create default-first-option placeholder="选择群聊或直接输入群号" style="width:100%">
          <el-option v-for="g in bot.groups" :key="g.groupId" :label="g.groupName + ' (' + g.groupId + ')'" :value="g.groupId"></el-option>
        </el-select>
      </el-form-item>
      <el-form-item label="目标好友" v-else>
        <el-select v-model="testDialog.targetId" filterable allow-create default-first-option placeholder="选择好友或直接输入 QQ 号" style="width:100%">
          <el-option v-for="f in bot.friends" :key="f.userId" :label="(f.remark || f.nickname) + ' (' + f.userId + ')'" :value="f.userId"></el-option>
        </el-select>
      </el-form-item>
      <el-form-item label="消息内容">
        <el-input v-model="testDialog.message" type="textarea" :rows="3" maxlength="500" show-word-limit placeholder="输入测试消息文本"></el-input>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="testDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="testDialog.loading" @click="submitTestMessage">发送</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 踢出 / 封禁 ==================== -->
  <el-dialog v-model="punishDialog.visible" :title="punishDialog.title" width="520px">
    <el-form label-width="90px">
      <el-form-item label="玩家">
        <el-input :model-value="punishDialog.playerName + ' (ID ' + punishDialog.playerId + ')'" disabled></el-input>
      </el-form-item>
      <el-form-item label="时长">
        <el-select v-model="punishDialog.duration" style="width:100%">
          <el-option v-for="opt in durationOptions" :key="opt.value" :label="opt.label" :value="opt.value"></el-option>
        </el-select>
      </el-form-item>
      <el-form-item label="原因">
        <el-input v-model="punishDialog.reason" placeholder="填写原因" maxlength="80" show-word-limit></el-input>
      </el-form-item>
    </el-form>
    <el-alert
      type="warning" :closable="false" show-icon
      title="服务端以封禁实现，'踢出' 也会产生短期封禁记录"
      style="margin-bottom:4px"></el-alert>
    <template #footer>
      <el-button @click="punishDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="punishDialog.loading" @click="submitPunish">确认</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 账号编辑 ==================== -->
  <el-dialog v-model="accountDialog.visible" :title="accountDialog.id ? '编辑账号' : '新建账号'" width="620px">
    <el-form label-width="90px">
      <el-form-item label="用户名" v-if="!accountDialog.id">
        <el-input v-model="accountDialog.username" placeholder="3-32 个字符"></el-input>
      </el-form-item>
      <el-form-item label="显示名">
        <el-input v-model="accountDialog.displayName" placeholder="留空则与用户名相同"></el-input>
      </el-form-item>
      <el-form-item label="初始密码" v-if="!accountDialog.id">
        <div style="display:flex;gap:8px;width:100%">
          <el-input v-model="accountDialog.password" placeholder="至少 8 位" style="flex:1"></el-input>
          <el-button @click="accountDialog.password = randomPassword()">随机</el-button>
        </div>
      </el-form-item>
      <el-form-item label="快速预设">
        <el-button v-for="p in meta.presets" :key="p.key" size="small" @click="applyPreset(p)">{{ p.name }}</el-button>
        <el-button size="small" @click="accountDialog.permissionKeys = []">清空</el-button>
      </el-form-item>
      <el-form-item label="权限">
        <el-checkbox-group v-model="accountDialog.permissionKeys">
          <div class="perm-list">
            <div class="perm-item" v-for="p in meta.permissions" :key="p.key">
              <el-checkbox :value="p.key">{{ p.name }}</el-checkbox>
              <span class="perm-desc">{{ p.description }}</span>
            </div>
          </div>
        </el-checkbox-group>
      </el-form-item>
      <el-form-item label="启用">
        <el-switch v-model="accountDialog.isEnabled" :disabled="accountDialog.isBuiltIn"></el-switch>
        <span v-if="accountDialog.isBuiltIn" class="muted" style="margin-left:12px">内置账号不可禁用</span>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="accountDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="accountDialog.loading" @click="saveAccount">保存</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 修改自己密码 ==================== -->
  <el-dialog v-model="passwordDialog.visible" title="修改密码" width="460px">
    <el-form label-width="90px">
      <el-form-item label="当前密码">
        <el-input v-model="passwordDialog.current" type="password" show-password></el-input>
      </el-form-item>
      <el-form-item label="新密码">
        <el-input v-model="passwordDialog.next" type="password" show-password placeholder="至少 8 位"></el-input>
      </el-form-item>
    </el-form>
    <el-alert
      type="info" :closable="false" show-icon
      title="若开启了启动重置密码，下次重启后仍会随机生成新密码"
      style="margin-bottom:4px"></el-alert>
    <template #footer>
      <el-button @click="passwordDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="passwordDialog.loading" @click="submitPassword">保存</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 更新服务器（SteamCMD） ==================== -->
  <el-dialog v-model="updateManagement.visible" title="SteamCMD 更新" width="min(760px, 94vw)"
             :close-on-click-modal="false" @close="closeUpdateManagement">
    <el-tabs v-model="updateManagement.tab" @tab-change="onUpdateManagementTab">
      <el-tab-pane label="单服更新" name="single">
        <p v-if="updateDialog.serverName" class="muted" style="margin-top:0">当前服务器 · {{ updateDialog.serverName }}</p>
        <div v-loading="updateDialog.loading">
          <template v-if="updateDialog.status">
            <el-descriptions :column="1" border size="small" style="margin-bottom:12px">
              <el-descriptions-item label="状态">
                <el-tag :type="updateStateType(updateDialog.status.state)" effect="dark" size="small">
                  {{ updateStateText(updateDialog.status.state) }}
                </el-tag>
                <span v-if="updateDialog.status.startedAt" class="muted" style="margin-left:8px">
                  {{ fmtTime(updateDialog.status.startedAt) }}
                  <template v-if="updateDialog.status.finishedAt"> → {{ fmtTime(updateDialog.status.finishedAt) }}</template>
                  <template v-if="updateDialog.status.requestedBy">（{{ updateDialog.status.requestedBy }}）</template>
                </span>
              </el-descriptions-item>
              <el-descriptions-item label="SteamCMD">
                <el-tag size="small" :type="updateDialog.status.steamCmdFound ? 'success' : updateDialog.status.steamCmdError ? 'danger' : 'info'">
                  {{ updateDialog.status.steamCmdFound ? '已找到' : updateDialog.status.steamCmdError ? '路径无效' : '按需自动下载' }}
                </el-tag>
                <code style="margin-left:8px;word-break:break-all">{{ updateDialog.status.steamCmdPath }}</code>
              </el-descriptions-item>
              <el-descriptions-item label="安装目录">
                <el-tag size="small" :type="updateDialog.status.installDirectoryExists ? 'success' : 'danger'">
                  {{ updateDialog.status.installDirectoryExists ? '存在' : '不存在' }}
                </el-tag>
                <code style="margin-left:8px;word-break:break-all">{{ updateDialog.status.installDirectory || '-' }}</code>
              </el-descriptions-item>
              <el-descriptions-item label="App Id">{{ updateDialog.status.steamAppId }}</el-descriptions-item>
              <el-descriptions-item label="当前安装版本">
                {{ updateDialog.status.liveBuildId ? 'Build ' + updateDialog.status.liveBuildId : '未找到本地 Steam 安装清单' }}
              </el-descriptions-item>
              <el-descriptions-item :label="'最新版本（' + updateVersionBranch + '）'">
                <span v-if="updateDialog.status.version?.checking">正在查询 Steam…</span>
                <template v-else-if="updateVersion?.latestBuildId">
                  Build {{ updateVersion.latestBuildId }}
                  <el-tag v-if="updateDialog.status.liveBuildId" size="small"
                          :type="updateVersion.latestBuildId === updateDialog.status.liveBuildId ? 'success' : 'warning'">
                    {{ updateVersion.latestBuildId === updateDialog.status.liveBuildId ? '已是最新' : '版本不同' }}
                  </el-tag>
                </template>
                <span v-else>{{ updateVersion?.error || '待查询' }}</span>
                <el-button link type="primary" :loading="updateDialog.requestingVersion || !!updateDialog.status.version?.checking"
                           :disabled="updateActive || !!updateDialog.status.steamCmdError"
                           @click="checkUpdateVersion">查询最新</el-button>
              </el-descriptions-item>
              <el-descriptions-item v-if="updateDialog.status.stagedBuildId && updateActive" label="暂存版本">
                Build {{ updateDialog.status.stagedBuildId }}
              </el-descriptions-item>
              <el-descriptions-item v-if="updateDialog.status.triggerReason" label="切换时机">
                {{ updateTriggerText(updateDialog.status.triggerReason) }}
              </el-descriptions-item>
              <el-descriptions-item v-if="updateDialog.status.rollbackAvailable" label="回滚目录">
                <code style="word-break:break-all">{{ updateDialog.status.rollbackDirectory }}</code>
              </el-descriptions-item>
              <el-descriptions-item v-if="updateDialog.status.exitCode !== null && updateDialog.status.exitCode !== undefined" label="退出码">
                {{ updateDialog.status.exitCode }}
              </el-descriptions-item>
            </el-descriptions>

            <div v-if="updateActive && updateDialog.status.progressPercent !== null && updateDialog.status.progressPercent !== undefined"
                 style="margin-bottom:10px">
              <div class="muted" style="margin-bottom:4px">SteamCMD：{{ updateDialog.status.progressPhase || '-' }}</div>
              <el-progress :percentage="Math.round(updateDialog.status.progressPercent * 10) / 10" :stroke-width="14"></el-progress>
            </div>
            <el-alert v-if="updateDialog.status.steamCmdError" type="error" :closable="false" show-icon style="margin-bottom:10px"
                      :title="updateDialog.status.steamCmdError"></el-alert>
            <el-alert v-if="updateDialog.status.sharedInstallServers?.length" type="info" :closable="false" show-icon style="margin-bottom:10px"
                      :title="'共用此安装目录的实例：' + updateDialog.status.sharedInstallServers.join('、')"
                      description="更新只切换当前实例，其余实例可继续运行。当前实例将在切换时使用独立安装目录，并保留可回滚的旧版本。"></el-alert>
            <el-alert v-if="updateDialog.status.state === 'pending'" type="info" :closable="false" show-icon style="margin-bottom:10px"
                      title="等待回合结束后更新">
              <div style="line-height:1.7">
                新版本已下载到暂存目录，服务器继续以当前版本运行；已对游戏下发 restartnextround，
                当前回合结束时会自动切换到新版本并重启。
                <template v-if="updateDialog.status.pendingDeadline">
                  最迟 <b>{{ fmtTime(updateDialog.status.pendingDeadline) }}</b> 超时后立即切换。
                </template>
                <br>也可以点「立即更新」不再等待（在线玩家会掉线），或「取消更新」放弃本次更新。
              </div>
            </el-alert>
            <el-alert v-if="(updateDialog.status.state === 'failed' || updateDialog.status.state === 'rolledback') && updateDialog.status.error" type="error" :closable="false" show-icon
                      :title="updateDialog.status.error" style="margin-bottom:10px"></el-alert>
            <el-alert v-if="updateDialog.status.state === 'canceled' && updateDialog.status.message" type="info" :closable="false" show-icon
                      :title="updateDialog.status.message" style="margin-bottom:10px"></el-alert>
            <el-alert v-if="updateDialog.status.state === 'succeeded' && updateDialog.status.message" type="success" :closable="false" show-icon
                      :title="updateDialog.status.message" style="margin-bottom:10px"></el-alert>

            <el-form v-if="!updateActive" label-width="110px" style="margin-bottom:6px">
              <el-form-item label="切换时机">
                <el-radio-group v-model="updateDialog.form.mode">
                  <el-radio-button v-for="opt in UPDATE_MODE_OPTIONS" :key="opt.value" :value="opt.value" :label="opt.value">{{ opt.label }}</el-radio-button>
                </el-radio-group>
                <div class="muted" style="width:100%;margin-top:4px;line-height:1.5">
                  {{ (UPDATE_MODE_OPTIONS.find(o => o.value === updateDialog.form.mode) || {}).desc }}
                </div>
              </el-form-item>
              <steam-branch-picker :form="updateDialog.form" />
              <el-form-item label="选项">
                <div class="perm-list">
                  <el-checkbox v-model="updateDialog.form.validate">校验全部文件（耗时更长）</el-checkbox>
                  <el-checkbox v-model="updateDialog.form.restartAfter">服务器未运行时，更新后也启动它</el-checkbox>
                </div>
              </el-form-item>
            </el-form>

            <div class="terminal-window">
              <div class="terminal-header">
                <div class="terminal-title">
                  <span>更新日志</span>
                </div>
              </div>
              <div class="terminal" ref="updateLogRef" style="height:260px">
                <div v-if="!updateDialog.status.lines || updateDialog.status.lines.length === 0" class="terminal-empty">（暂无更新日志）</div>
                <div v-for="line in updateDialog.status.lines" :key="line.seq" class="term-line">
                  <span class="term-time">{{ timeOnly(line.time) }}</span>
                  <span :style="{ color: updateLineColor(line.level) }">{{ line.text }}</span>
                </div>
              </div>
            </div>
          </template>
        </div>
      </el-tab-pane>
      <el-tab-pane label="批量更新" name="batch">
      <el-alert v-if="batchUpdate.error" type="error" :title="batchUpdate.error" :closable="false" show-icon style="margin-bottom:12px" />
      <div v-loading="batchUpdate.loading">
        <template v-if="batchUpdate.status && !batchUpdate.status.active">
          <fieldset style="margin:0 0 16px;padding:10px 12px;border:1px solid var(--el-border-color);border-radius:6px">
            <legend>选择服务器</legend>
            <el-checkbox :model-value="local.servers.length > 0 && batchUpdate.serverIds.length === local.servers.length"
                         :indeterminate="batchUpdate.serverIds.length > 0 && batchUpdate.serverIds.length < local.servers.length"
                         @change="value => batchUpdate.serverIds = value ? local.servers.map(server => server.id) : []">全选服务器</el-checkbox>
            <el-checkbox-group v-model="batchUpdate.serverIds">
              <el-checkbox v-for="server in local.servers" :key="server.id" :value="server.id">
                {{ server.name || server.id }}
              </el-checkbox>
            </el-checkbox-group>
          </fieldset>
          <el-form label-position="top">
            <el-form-item label="切换时机">
              <el-select v-model="batchUpdate.mode">
                <el-option v-for="option in UPDATE_MODE_OPTIONS" :key="option.value" :label="option.label" :value="option.value" />
              </el-select>
              <div class="muted">{{ UPDATE_MODE_OPTIONS.find(option => option.value === batchUpdate.mode)?.desc }}</div>
            </el-form-item>
            <steam-branch-picker :form="batchUpdate" :inherit="true" />
            <el-checkbox v-model="batchUpdate.validate">校验全部文件</el-checkbox>
          </el-form>
        </template>
        <p v-if="batchUpdate.status?.active" class="muted" role="status">按选择顺序逐台更新。当前实例完成后，下一台才开始。</p>
        <el-table v-if="batchUpdate.status?.items.length" :data="batchUpdate.status.items" row-key="serverId" style="margin-top:14px">
          <el-table-column prop="name" label="服务器" min-width="110" />
          <el-table-column label="进度" min-width="150">
            <template #default="{ row }">
              <el-tag :type="updateStateType(row.state)">{{ updateStateText(row.state) }}</el-tag>
            </template>
          </el-table-column>
          <el-table-column prop="message" label="结果" min-width="170" show-overflow-tooltip />
        </el-table>
      </div>
      </el-tab-pane>
      <el-tab-pane v-for="plan in UPDATE_PLAN_TABS" :key="plan.value" :label="plan.label" :name="plan.value" lazy>
        <el-alert v-if="updatePlans.forms[plan.value].error || updatePlans.error" type="error" :title="updatePlans.forms[plan.value].error || updatePlans.error" :closable="false" show-icon style="margin-bottom:12px" />
        <div v-loading="updatePlans.loading">
          <template v-if="updatePlans.data">
            <fieldset style="margin:0 0 16px;padding:10px 12px;border:1px solid var(--el-border-color);border-radius:6px">
              <legend>选择服务器</legend>
              <el-checkbox :model-value="local.servers.length > 0 && updatePlans.forms[plan.value].serverIds.length === local.servers.length"
                           :indeterminate="updatePlans.forms[plan.value].serverIds.length > 0 && updatePlans.forms[plan.value].serverIds.length < local.servers.length"
                           @change="value => updatePlans.forms[plan.value].serverIds = value ? local.servers.map(server => server.id) : []">全选服务器</el-checkbox>
              <el-checkbox-group v-model="updatePlans.forms[plan.value].serverIds">
                <el-checkbox v-for="server in local.servers" :key="server.id" :value="server.id">
                  {{ server.name || server.id }}
                </el-checkbox>
              </el-checkbox-group>
            </fieldset>
            <el-form label-position="top">
              <steam-branch-picker :form="updatePlans.forms[plan.value]" :inherit="true" :scheduled="true" />
              <template v-if="plan.value === 'daily'">
                <el-form-item :label="'每日检查时间（托管主机：' + updatePlans.data.timeZone + '）'">
                  <el-time-picker v-model="updatePlans.forms.daily.dailyAt" format="HH:mm" value-format="HH:mm" />
                </el-form-item>
                <el-form-item label="发现新版本时">
                  <el-radio-group v-model="updatePlans.forms.daily.autoUpdate">
                    <el-radio-button :value="false">弹窗提醒</el-radio-button>
                    <el-radio-button :value="true">自动更新</el-radio-button>
                  </el-radio-group>
                </el-form-item>
              </template>
              <el-form-item v-else label="预约时间（浏览器本地时间）">
                <el-date-picker v-model="updatePlans.forms.appointment.updateAt" type="datetime" format="YYYY-MM-DD HH:mm" placeholder="选择日期和时间" />
                <div class="muted">到点检查 Steam 版本，有新版的服务器才进入更新队列。</div>
              </el-form-item>
              <el-form-item v-if="plan.value === 'appointment' || updatePlans.forms.daily.autoUpdate" label="切换时机">
                <el-select v-model="updatePlans.forms[plan.value].mode">
                  <el-option v-for="option in UPDATE_MODE_OPTIONS" :key="option.value" :label="option.label" :value="option.value" />
                </el-select>
              </el-form-item>
            </el-form>
            <el-table :data="updatePlans.data.schedules.filter(item => plan.value === 'daily' ? item.dailyAt : item.updateAt)" row-key="id" :empty-text="plan.emptyText" style="margin-top:14px">
              <el-table-column label="计划" min-width="175">
                <template #default="{ row }">
                  <div>分支 · {{ row.betaBranch || '沿用各服默认' }}</div>
                  <div>{{ row.dailyAt ? '每天 ' + row.dailyAt : fmtTime(row.updateAt) }}</div>
                  <div class="muted">{{ row.dailyAt ? (row.autoUpdate ? '发现新版后自动更新' : '发现新版后提醒') : '预约更新' }}</div>
                </template>
              </el-table-column>
              <el-table-column label="服务器与最新结果" min-width="235">
                <template #default="{ row }">
                  <div>{{ row.serverIds.map(id => local.servers.find(server => server.id === id)?.name || id).join('、') }}</div>
                  <div v-if="updatePlans.data.runningIds.includes(row.id)" class="muted">正在执行</div>
                  <template v-else-if="row.lastRunAt">
                    <div class="muted">{{ fmtTime(row.lastRunAt) }}</div>
                    <div v-for="result in row.results" :key="result.serverId">
                      {{ result.name }} · {{ result.message || updateStateText(result.state) }}
                    </div>
                  </template>
                  <div v-else class="muted">等待执行</div>
                </template>
              </el-table-column>
              <el-table-column label="操作" width="78">
                <template #default="{ row }">
                  <el-button link type="danger" :loading="updatePlans.deleting === row.id"
                             :disabled="updatePlans.data.runningIds.includes(row.id)" @click="removeUpdatePlan(row.id)">删除</el-button>
                </template>
              </el-table-column>
            </el-table>
          </template>
        </div>
      </el-tab-pane>
    </el-tabs>
    <template #footer>
      <el-button @click="updateManagement.visible = false">关闭</el-button>
      <template v-if="updateManagement.tab === 'single'">
        <el-button v-if="updateActive && ['queued','staging','updating','pending'].includes(updateDialog.status.state)"
                   :loading="updateDialog.acting === 'cancel'" @click="updateAction('cancel')">取消更新</el-button>
        <el-button v-if="updateActive && ['staging','updating','pending'].includes(updateDialog.status.state) && updateDialog.status.mode !== 'inplace'"
                   type="danger" :loading="updateDialog.acting === 'apply-now'" @click="updateAction('apply-now')">立即更新</el-button>
        <el-button v-if="!updateActive && updateDialog.status && updateDialog.status.rollbackAvailable"
                   :loading="updateDialog.acting === 'rollback'" @click="updateAction('rollback')">回滚到上一版本</el-button>
        <el-button v-if="!updateActive" type="warning" :loading="updateDialog.submitting"
                   :disabled="!updateDialog.status || !!updateDialog.status.steamCmdError || !updateDialog.status.installDirectoryExists"
                   @click="submitUpdate">开始更新</el-button>
      </template>
      <template v-else-if="updateManagement.tab === 'batch'">
        <el-button v-if="batchUpdate.status?.active" :disabled="batchUpdate.status.cancelRequested || !batchUpdate.status.items.some(item => item.state === 'batchQueued')"
                   :loading="batchUpdate.acting" @click="cancelQueuedUpdates">停止后续更新</el-button>
        <el-button v-else type="primary" :loading="batchUpdate.acting" :disabled="!batchUpdate.status || !batchUpdate.serverIds.length || batchUpdate.loading"
                   @click="submitBatchUpdate">{{ batchUpdate.serverIds.length && batchUpdate.serverIds.length === local.servers.length ? '更新全部服务器' : '开始批量更新' }}</el-button>
      </template>
      <el-button v-else type="primary" :loading="updatePlans.saving === updateManagement.tab"
                 :disabled="!updatePlans.data || !updatePlans.forms[updateManagement.tab].serverIds.length"
                 @click="saveUpdatePlan(updateManagement.tab)">{{ updateManagement.tab === 'daily' ? '保存自动检查' : '保存预约' }}</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 服务器配置（LocalAdmin） ==================== -->
  <el-dialog v-model="serverDialog.visible"
             :title="serverDialog.isEdit ? '编辑服务器' : '添加服务器'" width="720px">
    <el-alert v-if="serverDialog.warning" type="warning" :closable="false" show-icon
              :title="serverDialog.warning" style="margin-bottom:12px"></el-alert>

    <el-form label-width="110px">
      <el-form-item label="名称">
        <el-input v-model="serverDialog.form.name" placeholder="面板上显示的名字，例如「主服 31440」"></el-input>
      </el-form-item>

      <el-form-item label="标识（Id）">
        <el-input v-model="serverDialog.form.id" :disabled="serverDialog.isEdit"
                  placeholder="接口路径用，留空按名称自动生成"></el-input>
        <span class="muted" v-if="serverDialog.isEdit">编辑时不可修改，避免接口路径失效</span>
      </el-form-item>

      <el-form-item label="可执行文件">
        <div style="display:flex;gap:8px;width:100%">
          <el-input v-model="serverDialog.form.executablePath"
                    placeholder="SCPSL.exe 的完整路径" style="flex:1"></el-input>
          <el-button :loading="serverDialog.discovering" @click="discoverExecutable(false)">自动查找</el-button>
        </div>
        <div v-if="serverDialog.candidates.length > 1" style="margin-top:6px;width:100%">
          <el-select v-model="serverDialog.form.executablePath"
                     placeholder="或从探测到的路径中选择" style="width:100%">
            <el-option v-for="c in serverDialog.candidates" :key="c" :label="c" :value="c"></el-option>
          </el-select>
        </div>
        <span class="muted">{{ serverDialog.hint || '留空可按「自动查找」：优先取本机正在运行的 SCPSL 进程，其次扫 Steam 各库目录' }}</span>
      </el-form-item>

      <el-form-item label="工作目录">
        <el-input v-model="serverDialog.form.workingDirectory"
                  placeholder="留空则用可执行文件所在目录"></el-input>
      </el-form-item>

      <el-form-item label="游戏端口">
        <el-input-number v-model="serverDialog.form.gamePort" :min="1" :max="65535"
                         controls-position="right"></el-input-number>
        <span class="muted" style="margin-left:10px">对应游戏 -port，多台不能重复</span>
      </el-form-item>

      <el-form-item label="额外参数">
        <el-input v-model="serverDialog.form.extraArguments"
                  placeholder="透传给游戏的参数，可留空；含空格的值用双引号包裹"></el-input>
      </el-form-item>

      <el-form-item label="启动与崩溃">
        <div class="perm-list">
          <el-checkbox v-model="serverDialog.form.autoStart">机器人启动时自动拉起</el-checkbox>
          <el-checkbox v-model="serverDialog.form.restartOnCrash">崩溃后自动重启</el-checkbox>
          <el-checkbox v-model="serverDialog.form.enableHeartbeat">静默崩溃检测（心跳）</el-checkbox>
        </div>
      </el-form-item>

      <el-form-item label="重启次数上限">
        <el-input-number v-model="serverDialog.form.restartLimit" :min="0" :max="100"
                         controls-position="right"></el-input-number>
        <span class="muted" style="margin-left:10px">时间窗口内最多自动拉起几次，0 = 不自动重启</span>
      </el-form-item>

      <el-form-item label="内存回收上限">
        <el-input-number v-model="serverDialog.form.memoryRestartLimitMb" :min="0" :max="2147483647" :precision="0"
                         controls-position="right"></el-input-number>
        <span class="muted" style="margin-left:10px">MiB，持续超限后在回合结束时重启，空服立即回收。0 = 关闭</span>
      </el-form-item>

      <el-form-item label="SteamCMD 安装目录">
        <el-input v-model="serverDialog.form.installDirectory"
                  placeholder="「更新服务器」时的 force_install_dir，留空则用可执行文件所在目录"></el-input>
      </el-form-item>

      <el-form-item label="更新分支">
        <el-input v-model="serverDialog.form.betaBranch" style="width:220px"
                  placeholder="留空沿用全局配置"></el-input>
        <span class="muted" style="margin-left:10px">Steam beta 分支名，public = 正式版</span>
      </el-form-item>

      <el-form-item label="控制台显示">
        <el-select v-model="serverDialog.form.consoleLevel" style="width:220px">
          <el-option v-for="o in local.consoleLevels" :key="o.key" :label="o.label" :value="o.key"></el-option>
        </el-select>
        <span class="muted" style="margin-left:10px">「服务器进程」页控制台采集哪些输出</span>
      </el-form-item>

      <el-collapse>
        <el-collapse-item title="高级：心跳阈值 / 缓冲 / 输出" name="adv">
          <el-form label-width="150px">
            <el-form-item label="心跳超时阈值（秒）">
              <el-input-number v-model="serverDialog.form.heartbeatSpanMaxThreshold" :min="5" :max="3600"
                               controls-position="right"></el-input-number>
            </el-form-item>
            <el-form-item label="异常后重启倒计时（秒）">
              <el-input-number v-model="serverDialog.form.heartbeatRestartInSeconds" :min="1" :max="600"
                               controls-position="right"></el-input-number>
            </el-form-item>
            <el-form-item label="限流窗口（秒）">
              <el-input-number v-model="serverDialog.form.restartTimeWindowSeconds" :min="10" :max="86400"
                               controls-position="right"></el-input-number>
            </el-form-item>
            <el-form-item label="优雅停止等待（秒）">
              <el-input-number v-model="serverDialog.form.gracefulStopTimeoutSeconds" :min="1" :max="600"
                               controls-position="right"></el-input-number>
            </el-form-item>
            <el-form-item label="机器人→游戏 缓冲">
              <el-input-number v-model="serverDialog.form.laToSlBufferSize" :min="101" :step="1000"
                               controls-position="right"></el-input-number>
              <span class="muted" style="margin-left:10px">对应 -rxbuffer</span>
            </el-form-item>
            <el-form-item label="游戏→机器人 缓冲">
              <el-input-number v-model="serverDialog.form.slToLaBufferSize" :min="351" :step="10000"
                               controls-position="right"></el-input-number>
              <span class="muted" style="margin-left:10px">对应 -txbuffer</span>
            </el-form-item>
            <el-form-item label="输出选项">
              <div class="perm-list">
                <el-checkbox v-model="serverDialog.form.disableAnsiColors">禁用游戏端 ANSI 颜色</el-checkbox>
              <span class="muted">stdout/stderr 始终完整采集；实时显示由控制台级别决定</span>
              </div>
            </el-form-item>
          </el-form>
        </el-collapse-item>
      </el-collapse>
    </el-form>

    <template #footer>
      <el-button @click="serverDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="serverDialog.loading" @click="saveServer">保存</el-button>
    </template>
  </el-dialog>

  <!-- ============ 查看配置（对应官方 lacfg） ============ -->
  <el-dialog v-model="localConfigDialog.visible" title="当前配置（对应官方指令 lacfg）" width="760px">
    <div v-if="localConfigDialog.data">
      <el-descriptions :column="2" border size="small">
        <el-descriptions-item label="能力状态">
          {{ localConfigDialog.data.enabled ? '已启用' : '未启用' }}
        </el-descriptions-item>
        <el-descriptions-item label="托管服务器数">{{ localConfigDialog.data.serverCount }}</el-descriptions-item>
        <el-descriptions-item label="配置来源">
          {{ localConfigDialog.data.source === 'config-file' ? '配置文件' : 'appsettings 种子' }}
        </el-descriptions-item>
        <el-descriptions-item label="控制台缓冲行数">
          {{ localConfigDialog.data.global.consoleBufferLines }}
        </el-descriptions-item>
        <el-descriptions-item label="日志目录">{{ localConfigDialog.data.global.logDirectory }}</el-descriptions-item>
        <el-descriptions-item label="写日志文件">
          {{ localConfigDialog.data.global.writeLogFiles ? '是' : '否' }}
        </el-descriptions-item>
        <el-descriptions-item label="日志保留天数">
          {{ localConfigDialog.data.global.logExpirationDays > 0
             ? localConfigDialog.data.global.logExpirationDays + ' 天' : '不清理' }}
        </el-descriptions-item>
        <el-descriptions-item label="默认可执行文件">
          {{ localConfigDialog.data.global.defaultExecutablePath || '（未设置，靠自动探测）' }}
        </el-descriptions-item>
      </el-descriptions>

      <h4 style="margin:16px 0 6px">路径</h4>
      <p class="muted" style="word-break:break-all;margin:0 0 4px">
        服务器定义：{{ localConfigDialog.data.serversConfigPath }}
        （{{ localConfigDialog.data.serversConfigExists ? '已存在' : '尚未生成' }}）
      </p>
      <p class="muted" style="word-break:break-all;margin:0">
        内容根目录：{{ localConfigDialog.data.contentRoot }}
      </p>

      <h4 style="margin:16px 0 6px">托管服务器</h4>
      <el-table :data="localConfigDialog.data.servers" border size="small" max-height="240">
        <el-table-column prop="id" label="Id" width="120"></el-table-column>
        <el-table-column prop="name" label="名称"></el-table-column>
        <el-table-column prop="gamePort" label="端口" width="90"></el-table-column>
        <el-table-column label="控制台级别" width="120">
          <template #default="{ row }">{{ localLevelLabel(row.consoleLevel) }}</template>
        </el-table-column>
        <el-table-column label="自动启动" width="90">
          <template #default="{ row }">{{ row.autoStart ? '是' : '否' }}</template>
        </el-table-column>
      </el-table>
    </div>
    <el-empty v-else description="加载中…"></el-empty>
    <template #footer>
      <el-button @click="localConfigDialog.visible = false">关闭</el-button>
    </template>
  </el-dialog>

  <!-- ============ 内置命令说明（对应官方 help） ============ -->
  <el-dialog v-model="localHelpVisible" title="命令说明（对应官方指令 help）" width="880px">
    <h4 style="margin:0 0 8px">一、LocalAdmin 本地命令</h4>
    <p class="muted" style="margin:0 0 8px">
      官方 <code>help</code> 输出的「LocalAdmin Commands」一节的完整对应关系 —— 已实现的都做成了面板按钮/开关。
    </p>
    <el-table :data="localCommandMap" border size="small">
      <el-table-column prop="command" label="指令" width="125"></el-table-column>
      <el-table-column prop="official" label="官方说明" width="330"></el-table-column>
      <el-table-column prop="panel" label="面板对应"></el-table-column>
      <el-table-column label="状态" width="92" align="center">
        <template #default="{ row }">
          <el-tag size="small" :type="row.implemented ? 'success' : 'info'">
            {{ row.implemented ? '已实现' : '未实现' }}
          </el-tag>
        </template>
      </el-table-column>
    </el-table>
    <p class="muted" style="margin:8px 0 0">
      <b>P（Plugin Manager）未实现</b>的原因：它是「给游戏侧装插件」的工具（拉 GitHub release 写入游戏插件目录、
      记录版本、保存 PAT），与本模块「托管进程」的职责正交，工程量另算；且其插件源来自 <code>PluginAliases</code>
      配置，需要先配好才有意义。详见 <code>LocalAdmin面板实现.md</code> §7.4。
    </p>

    <h4 style="margin:18px 0 8px">二、游戏控制台命令</h4>
    <el-alert type="success" :closable="false" show-icon
              title="游戏自带命令不需要单独实现 —— 面板会把未命中本地命令的输入原样透传给游戏执行"></el-alert>
    <p class="muted" style="margin:8px 0 0">
      官方 <code>help</code> 输出的「Game Commands」一节属于<b>游戏与插件</b>，不是 LocalAdmin 的能力。
      包括游戏原生命令（<code>roundrestart</code>、<code>players</code>、<code>srvcfg</code>、<code>reload</code>、
      <code>labapi</code>、<code>forcestart</code> …），以及已装插件注册的命令
      （LabAPI/EXILED 的 <code>pluginmanager</code>、<code>customroles</code>/<code>customitems</code>，以及你自己插件里的那些）。
    </p>
    <p class="muted" style="margin:8px 0 12px">
      因为这份清单会随<b>已装插件变化</b>，硬编码到面板里必然会过时。要看当前真实清单，
      让游戏自己打印即可：在命令框执行 <code>help</code>，输出会出现在下方终端里。
    </p>
    <el-button type="primary" plain :disabled="!localRunning" @click="runGameHelp">
      在游戏控制台执行 help
    </el-button>
    <span class="muted" style="margin-left:10px" v-if="!localRunning">（服务器未运行，无法执行）</span>

    <template #footer>
      <el-button @click="localHelpVisible = false">关闭</el-button>
    </template>
  </el-dialog>

  <!-- ============ 许可与致谢（对应官方 license） ============ -->
  <el-dialog v-model="localLicenseVisible" title="许可与致谢（对应官方指令 license）" width="720px">
    <p style="margin-top:0">
      本功能复刻自 Northwood Studios 开源的
      <a href="https://github.com/northwood-studios/LocalAdmin-V2" target="_blank" rel="noreferrer">LocalAdmin-V2</a>，
      包括其控制台 TCP 协议与本地命令集。
    </p>
    <el-alert type="info" :closable="false" show-icon
              title="LocalAdmin-V2 采用 MIT 许可（Copyright by Łukasz &quot;zabszk&quot; Jurczyk and KernelError, 2019 - 2026）"
              style="margin-bottom:10px"></el-alert>
    <pre class="license-block">Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.</pre>
    <p class="muted">
      另：LocalAdmin 内含 Utf8Json（Yoshifumi Kawai，MIT 许可）；本面板前端使用 Vue 3 与 Element Plus。
    </p>
    <template #footer>
      <el-button @click="localLicenseVisible = false">关闭</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 玩家数据编辑 / 新建 ==================== -->
  <el-dialog v-model="playerDialog.visible" :title="playerDialog.isEdit ? '编辑玩家数据' : '新建玩家记录'" width="560px">
    <el-form label-width="100px">
      <el-form-item label="玩家 ID">
        <el-input v-model="playerDialog.form.id" :disabled="playerDialog.isEdit" placeholder="Steam64 ID 或游戏内唯一标识"></el-input>
      </el-form-item>
      <el-form-item label="玩家昵称">
        <el-input v-model="playerDialog.form.playerName" placeholder="游戏内昵称"></el-input>
      </el-form-item>
      <el-form-item label="绑定 QQ">
        <el-input v-model.number="playerDialog.form.qqId" placeholder="QQ 号码（选填）"></el-input>
      </el-form-item>
      <el-form-item label="管理员身份">
        <el-switch v-model="playerDialog.form.isAdmin"></el-switch>
      </el-form-item>
      <el-form-item label="管理组备注" v-if="playerDialog.form.isAdmin">
        <el-input v-model="playerDialog.form.adminNote" placeholder="例如 owner / admin"></el-input>
      </el-form-item>
      <el-form-item label="游玩时长(秒)">
        <el-input-number v-model="playerDialog.form.playTimeSeconds" :min="0" controls-position="right"></el-input-number>
        <span class="muted" style="margin-left:8px">约 {{ formatPlayTime(playerDialog.form.playTimeSeconds) }}</span>
      </el-form-item>
      <el-form-item label="击杀玩家数">
        <el-input-number v-model="playerDialog.form.playersKilled" :min="0" controls-position="right"></el-input-number>
      </el-form-item>
      <el-form-item label="击杀 SCP 数">
        <el-input-number v-model="playerDialog.form.scpsKilled" :min="0" controls-position="right"></el-input-number>
      </el-form-item>
      <el-form-item label="死亡次数">
        <el-input-number v-model="playerDialog.form.deaths" :min="0" controls-position="right"></el-input-number>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="playerDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="playerDialog.saving" @click="savePlayer">保存</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 玩家排行榜 ==================== -->
  <el-dialog v-model="rankingDialog.visible" title="玩家数据排行榜" width="680px">
    <div class="toolbar">
      <el-radio-group v-model="rankingDialog.metric" @change="loadRankings">
        <el-radio-button label="playtime">游玩时长</el-radio-button>
        <el-radio-button label="kills">击杀玩家</el-radio-button>
        <el-radio-button label="scps">击杀 SCP</el-radio-button>
        <el-radio-button label="deaths">死亡次数</el-radio-button>
      </el-radio-group>
      <el-button :loading="rankingDialog.loading" @click="loadRankings" style="margin-left:auto">刷新</el-button>
    </div>
    <el-table :data="rankingDialog.items" border stripe v-loading="rankingDialog.loading" max-height="400">
      <el-table-column label="排名" width="70" align="center">
        <template #default="{ $index }">
          <el-tag size="small" :type="$index === 0 ? 'danger' : ($index === 1 ? 'warning' : ($index === 2 ? 'success' : 'info'))">
            #{{ $index + 1 }}
          </el-tag>
        </template>
      </el-table-column>
      <el-table-column prop="playerName" label="玩家昵称" min-width="140"></el-table-column>
      <el-table-column prop="id" label="ID" min-width="160" show-overflow-tooltip></el-table-column>
      <el-table-column label="数值" width="130" align="right">
        <template #default="{ row }">
          <b v-if="rankingDialog.metric === 'playtime'">{{ formatPlayTime(row.value) }}</b>
          <b v-else>{{ row.value }}</b>
        </template>
      </el-table-column>
      <el-table-column label="QQ" width="120">
        <template #default="{ row }">
          {{ row.qqId && row.qqId > 0 ? row.qqId : '-' }}
        </template>
      </el-table-column>
    </el-table>
    <template #footer>
      <el-button @click="rankingDialog.visible = false">关闭</el-button>
    </template>
  </el-dialog>

  <!-- ==================== 封禁编辑 / 新建 ==================== -->
  <el-dialog v-model="banDialog.visible" :title="banDialog.isEdit ? '编辑封禁记录' : '新增封禁记录'" width="560px">
    <el-form label-width="100px">
      <el-form-item label="目标 ID">
        <el-input v-model="banDialog.form.id" :disabled="banDialog.isEdit" placeholder="Steam64 ID 或游戏内唯一标识"></el-input>
      </el-form-item>
      <el-form-item label="目标 IP">
        <el-input v-model="banDialog.form.playerIP" placeholder="0.0.0.0"></el-input>
      </el-form-item>
      <el-form-item label="封禁时长">
        <el-select v-model="banDialog.durationPreset" placeholder="选择预设或自定义" style="width:100%" @change="onBanPresetChange">
          <el-option label="永久封禁" :value="-1"></el-option>
          <el-option label="10 分钟" :value="600"></el-option>
          <el-option label="1 小时" :value="3600"></el-option>
          <el-option label="1 天" :value="86400"></el-option>
          <el-option label="7 天" :value="604800"></el-option>
          <el-option label="30 天" :value="2592000"></el-option>
          <el-option label="自定义解封时间" :value="0"></el-option>
        </el-select>
      </el-form-item>
      <el-form-item label="解封时间" v-if="banDialog.durationPreset === 0">
        <el-date-picker v-model="banDialog.form.unbanTime" type="datetime" placeholder="选择解封具体时间" style="width:100%"></el-date-picker>
      </el-form-item>
      <el-form-item label="管理员 ID">
        <el-input v-model="banDialog.form.adminId" placeholder="执行管理员 ID"></el-input>
      </el-form-item>
      <el-form-item label="管理员名称">
        <el-input v-model="banDialog.form.adminName" placeholder="执行管理员昵称"></el-input>
      </el-form-item>
      <el-form-item label="封禁原因">
        <el-input v-model="banDialog.form.reason" type="textarea" :rows="3" placeholder="填写封禁原因"></el-input>
      </el-form-item>
    </el-form>
    <template #footer>
      <el-button @click="banDialog.visible = false">取消</el-button>
      <el-button type="primary" :loading="banDialog.saving" @click="saveBan">保存</el-button>
    </template>
  </el-dialog>
  </div>
`,
  setup() {
    const serversModule = useServers();
    const accountsModule = useAccounts();
    const localAdminModule = useLocalAdmin();
    const databaseModule = useDatabase();
    const botModule = useBot();

    return {
      ...serversModule,
      ...accountsModule,
      ...localAdminModule,
      ...databaseModule,
      ...botModule,
      can,
      fmtTime,
      meta,
      randomPassword,
    };
  }
};
