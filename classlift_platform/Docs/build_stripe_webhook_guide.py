from docx import Document
from docx.shared import Inches, Pt, RGBColor
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.enum.table import WD_TABLE_ALIGNMENT
from docx.oxml.ns import qn

OUT = r'C:\Users\yulan\source2\repos\classlift\classlift_platform\Docs\Stripe_Webhook_Plan_AddOn_处理指南_含EventId去重.docx'

def font(run, size=10.5, bold=False, color=None, name='Microsoft YaHei'):
    run.font.name = name
    run._element.rPr.rFonts.set(qn('w:eastAsia'), name)
    run.font.size = Pt(size)
    run.bold = bold
    if color:
        run.font.color.rgb = RGBColor(*color)

def para(doc, text='', style=None):
    p = doc.add_paragraph(style=style)
    p.paragraph_format.line_spacing = 1.1
    p.paragraph_format.space_after = Pt(5)
    font(p.add_run(text))
    return p

def bullet(doc, text):
    p = doc.add_paragraph(style='List Bullet')
    p.paragraph_format.space_after = Pt(3)
    font(p.add_run(text))

def code(doc, text):
    p = doc.add_paragraph()
    p.paragraph_format.left_indent = Inches(.25)
    p.paragraph_format.space_after = Pt(6)
    lines = text.splitlines()
    for i, line in enumerate(lines):
        r = p.add_run(line)
        font(r, 9, name='Consolas')
        if i < len(lines)-1: r.add_break()

def table(doc, headers, rows):
    t = doc.add_table(rows=1, cols=len(headers))
    t.style = 'Table Grid'; t.alignment = WD_TABLE_ALIGNMENT.CENTER
    for i, h in enumerate(headers):
        c = t.rows[0].cells[i]; c.text = ''
        r = c.paragraphs[0].add_run(h); font(r, 9.5, True, (255,255,255))
        tc = c._tc.get_or_add_tcPr(); shd = tc.find(qn('w:shd'))
        if shd is None:
            from docx.oxml import OxmlElement
            shd = OxmlElement('w:shd'); tc.append(shd)
        shd.set(qn('w:fill'), '5B7FA3')
    for row in rows:
        cells = t.add_row().cells
        for i, value in enumerate(row):
            cells[i].text = ''
            font(cells[i].paragraphs[0].add_run(str(value)), 9)
    doc.add_paragraph()

doc = Document()
s = doc.sections[0]
s.top_margin = Inches(.8); s.bottom_margin = Inches(.7); s.left_margin = Inches(.85); s.right_margin = Inches(.85)
for name in ['Normal', 'List Bullet']:
    st = doc.styles[name]; st.font.name = 'Microsoft YaHei'; st._element.rPr.rFonts.set(qn('w:eastAsia'), 'Microsoft YaHei'); st.font.size = Pt(10.5)
for name, size in [('Title', 19), ('Heading 1', 15), ('Heading 2', 12.5)]:
    st = doc.styles[name]; st.font.name = 'Microsoft YaHei'; st._element.rPr.rFonts.set(qn('w:eastAsia'), 'Microsoft YaHei'); st.font.size = Pt(size); st.font.bold = True; st.font.color.rgb = RGBColor(0,0,0)

p = doc.add_paragraph(style='Title'); p.alignment = WD_ALIGN_PARAGRAPH.CENTER; font(p.add_run('Stripe Plan 与 Add-on Webhook 处理指南'), 19, True)
p = doc.add_paragraph(); p.alignment = WD_ALIGN_PARAGRAPH.CENTER; font(p.add_run('首次购买、30 天 Trial、续费、失败、取消与幂等处理'), 11, False, (90,90,90))

doc.add_heading('一、先记住这五条结论', 1)
for x in ['Checkout 成功不等于本地 subscription 已完成同步；本地状态依赖 Stripe webhook。', 'Webhook 到达顺序不保证固定，不能假设 checkout.session.completed 一定先于 invoice.paid 或 customer.subscription.updated。', 'Plan 和 Add-on 的事件模型基本相同：Checkout 建立订阅，invoice 处理账单，subscription.updated 同步状态，subscription.deleted 确认取消。', '幂等核心是 StripeSubscriptionId 防止重复 subscription、StripeInvoiceId 防止重复 invoice，以及事件乱序时补建本地记录。', 'Trial 结束后只把 IsTrial 更新为 0；TrialStartDate 和 TrialEndDate 保留为历史记录。']: bullet(doc, x)

doc.add_heading('二、事件与系统方法', 1)
table(doc, ['Stripe 事件', 'Plan 方法', 'Add-on 方法', '作用'], [
    ('checkout.session.completed', 'ProcessPlanCheckoutCompletedAsync', 'ProcessAddOnCheckoutCompletedAsync', '创建或补建 subscription'),
    ('invoice.paid', 'ProcessPlanRecurringInvoicePaidAsync', 'ProcessAddOnRecurringInvoicePaidAsync', '更新 invoice、payment 和周期'),
    ('invoice.payment_failed', 'ProcessPlanRecurringInvoicePaymentFailedAsync', 'ProcessAddOnRecurringInvoicePaymentFailedAsync', '失败、PastDue 和 Grace'),
    ('customer.subscription.updated', 'ProcessPlanSubscriptionUpdatedAsync', 'ProcessAddOnSubscriptionUpdatedAsync', '同步 Trial、Active 和取消标志'),
    ('customer.subscription.deleted', 'ProcessPlanSubscriptionDeletedAsync', 'ProcessAddOnSubscriptionDeletedAsync', '确认 Stripe 取消')
])

doc.add_heading('三、Plan 首次购买', 1)
doc.add_heading('3.1 创建 Checkout Session', 2)
para(doc, '机构管理员选择 Plan 后，系统调用 StripeService.CreatePlanCheckoutSessionAsync。它不会直接创建本地 OrganizationSubscription，而是创建或更新 PendingPlanChange，并把关联信息写入 Stripe metadata。')
table(doc, ['metadata', '用途'], [('billing_scope = plan', '让 webhook 路由到 Plan'), ('organization_id', '定位组织'), ('plan_id', '定位 Plan'), ('pending_plan_change_id', '定位待付款变更'), ('is_initial_subscription', '判断是否首次 Plan subscription')])
para(doc, '首次购买的判断是：')
code(doc, 'var isInitialSubscription = existing == null;')
para(doc, '没有 Active 或 Trial 本地 Plan subscription 时，isInitialSubscription 为 true，Stripe Checkout 设置 30 天 Trial。')

doc.add_heading('3.2 三个关键事件的关系', 2)
table(doc, ['到达情况', '处理结果'], [
    ('checkout.session.completed 先到', 'ProcessPlanCheckoutCompletedAsync 创建 Trial 或 Active subscription。'),
    ('invoice.paid 先到', 'ProcessPlanRecurringInvoicePaidAsync 通过 EnsurePlanSubscriptionFromInvoiceAsync 补建 subscription，再处理 invoice/payment。'),
    ('customer.subscription.updated 先到', 'ProcessPlanSubscriptionUpdatedAsync 根据 Stripe metadata 补建 subscription，然后同步 Stripe 当前状态。')
])
para(doc, '后续事件用 StripeSubscriptionId 找到同一条记录，不会重复插入。')

doc.add_heading('四、Trial 结束后的 Plan 流程', 1)
para(doc, 'Trial 到期由 Stripe 的 subscription 状态和账单事件驱动，不依赖应用内部定时器。常见流程如下，但事件顺序可能不同：')
code(doc, 'customer.subscription.updated  (trialing → active)\n        ↓\ninvoice.paid                         (第一次正式扣款成功)')
table(doc, ['事件', '方法', '本地影响'], [
    ('customer.subscription.updated', 'ProcessPlanSubscriptionUpdatedAsync', 'trialing → Trial；active → Active；Active 时 IsTrial = 0；日期保留'),
    ('invoice.paid', 'ProcessPlanRecurringInvoicePaidAsync', '更新 invoice/payment 和计费周期；Trial 期间不提前改 Active'),
    ('invoice.payment_failed', 'ProcessPlanRecurringInvoicePaymentFailedAsync', '记录失败 invoice，进入 PastDue/Grace'),
    ('customer.subscription.deleted', 'ProcessPlanSubscriptionDeletedAsync', 'Stripe 确认删除后完成本地取消')
])
para(doc, 'Trial 结束后的目标结果：')
code(doc, 'Status = Active\nIsTrial = 0\nTrialStartDate = 保留\nTrialEndDate = 保留')

doc.add_heading('五、幂等与乱序处理', 1)
doc.add_heading('5.1 Subscription 幂等', 2)
para(doc, '所有创建 subscription 的路径都先按 StripeSubscriptionId 查询。重复 webhook 只能更新同一条本地记录，不能再次插入。')
doc.add_heading('5.2 Invoice 幂等', 2)
para(doc, 'Plan 和 Add-on 都按 StripeInvoiceId 检查或 upsert 本地 invoice。Stripe 重试同一个事件时，不应产生重复 invoice/payment。')
doc.add_heading('5.3 推荐的事件顺序心智模型', 2)
table(doc, ['顺序', '系统行为'], [
    ('checkout → invoice', 'checkout 建 subscription，invoice 更新账单'),
    ('invoice → checkout', 'invoice 补建 subscription，checkout 发现 StripeSubscriptionId 已存在后返回'),
    ('subscription.updated → checkout', 'updated 根据 metadata 补建 subscription，checkout 幂等返回'),
    ('重复事件', '按 StripeSubscriptionId、StripeInvoiceId 和本地状态处理')
])
para(doc, '当前主要使用业务键实现幂等；如需严格事件级幂等，可增加 Stripe EventId 表，保存已处理事件的 id、类型、时间和结果。')

doc.add_heading('六、Add-on 如何对应', 1)
para(doc, 'Add-on 与 Plan 没有本质区别，区别主要是 metadata、数据库表和 Plan eligibility 校验。')
table(doc, ['Plan', 'Add-on'], [
    ('billing_scope = plan', 'billing_scope = addon'), ('plan_id', 'addon_key'),
    ('ProcessPlanCheckoutCompletedAsync', 'ProcessAddOnCheckoutCompletedAsync'),
    ('ProcessPlanRecurringInvoicePaidAsync', 'ProcessAddOnRecurringInvoicePaidAsync'),
    ('ProcessPlanRecurringInvoicePaymentFailedAsync', 'ProcessAddOnRecurringInvoicePaymentFailedAsync'),
    ('ProcessPlanSubscriptionUpdatedAsync', 'ProcessAddOnSubscriptionUpdatedAsync'),
    ('ProcessPlanSubscriptionDeletedAsync', 'ProcessAddOnSubscriptionDeletedAsync'),
    ('OrganizationSubscription', 'OrganizationAddOnSubscription')
])
para(doc, 'Add-on 首次购买使用 is_initial_addon_subscription。首次购买创建 Trial，Trial 期间保持 Trial，Stripe 变成 active 后更新为 Active 并把 IsTrial 设为 0；Add-on 的 TrialStartDate 和 TrialEndDate 同样保留。')

doc.add_heading('七、Stripe EventId 事件级去重', 1)
para(doc, '系统在统一的 StripeWebhookController 入口验证 Stripe signature 后，使用 Stripe EventId 做事件级去重。新事件先执行对应的 Plan 或 Add-on 业务处理，业务处理成功后保存 EventId；再次收到相同 EventId 时直接返回，不重复执行。')
table(doc, ['覆盖范围', '事件'], [
    ('Plan', 'checkout.session.completed、invoice.paid、invoice.payment_failed、customer.subscription.updated、customer.subscription.deleted'),
    ('Add-on', 'checkout.session.completed、invoice.paid、invoice.payment_failed、customer.subscription.updated、customer.subscription.deleted')
])
para(doc, '事件级去重与业务级幂等是两层保护：EventId 防止同一个 webhook 事件重复处理；StripeSubscriptionId 防止重复创建同一个 subscription；StripeInvoiceId 防止重复创建同一个 invoice。三者需要同时保留，因为不同事件可能影响同一个 subscription。')
para(doc, '对应数据库表是 stripe_webhook_events，主键为 EventId，保存 EventType、ReceivedAt 和 ProcessedAt。对应 migration 是 AddStripeWebhookEventIdempotency。migration 必须执行到数据库后，事件级去重才会真正生效。')
para(doc, '如果不做 EventId 去重，Stripe 重试可能使同一事件重复进入完整业务流程，增加重复 invoice/payment、状态重复更新和并发冲突的风险；现有业务键保护可以减少部分重复，但不能替代事件级去重。')

doc.add_heading('八、排查顺序', 1)
for x in ['先查 Stripe Dashboard 的 StripeSubscriptionId 和当前状态。', '确认是否收到 checkout.session.completed、invoice.paid、customer.subscription.updated。', '核对 metadata 是否有 organization_id、plan_id 或 addon_key。', '检查本地是否有相同 StripeSubscriptionId。', '检查是否有相同 StripeInvoiceId。', '最后检查 Status、IsTrial、TrialStartDate、TrialEndDate、CurrentPeriodEnd 和 PendingPlanChange。']: bullet(doc, x)

doc.add_heading('九、最终心智模型', 1)
para(doc, '不要把某一个 webhook 当成唯一入口，也不要假设 webhook 顺序。每个事件都应能安全重复处理；本地记录缺失时，应根据 Stripe metadata 恢复 subscription。Stripe 是 subscription 生命周期的来源，本地数据库保存业务状态、账单和历史记录。')

f = doc.sections[0].footer.paragraphs[0]; f.alignment = WD_ALIGN_PARAGRAPH.CENTER; font(f.add_run('ClassLift Billing · Stripe Webhook 处理指南'), 8, False, (120,120,120))
doc.save(OUT)
print(OUT)
