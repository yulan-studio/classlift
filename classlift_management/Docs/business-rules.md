# ClassLift Business Rules

This file is the concise, canonical record of business rules confirmed by the product owner. It supports implementation decisions and will be the source for a future user manual.

## Courses and pricing

1. A course with a Session Count uses fixed per-session pricing.
   - Hourly Cost must be cleared, stored as null, and disabled on the Add Course form.
   - Session Cost is required.
2. A private course without a Session Count uses hourly pricing and requires Credit Tracking.
   - A Staff-managed private course must have a Session Count; flexible private courses without a Session Count can only be Coach-managed.
   - On Add Course, selecting a Staff-managed private course disables Hourly Cost and enables and requires Session Cost.
3. A Group course requires a Session Count and Session Cost.
4. Max Capacity is optional for a Group course. When supplied, it limits active registrations.
5. The Staff course list is paginated and can be filtered by Specialty, Provider, Course Type, and active status. Sorting and active filters are preserved while paging.

## Payment instructions

1. Token payments use the participant's Balance and do not use an organization-configured payment-instruction template. The Token payment message remains system-defined.
2. Direct payments use the organization's configurable Payment Instructions template. The default template is `Please pay {amount} for {payment_scope} using the payment method selected by the organization.` The supported placeholders are `{amount}` for the applicable amount and `{payment_scope}` for the activity session or course registration being paid.
3. The Direct payment instruction template is configured by Admin under Payment Settings, separate from Email Settings. Token payment instructions remain system-defined and do not use this template.
4. When Staff registers a participant in a course and selects Direct or Token payment, the system generates the fee description and the description field is not editable.

## Platform subscription billing

1. When an automatic Plan subscription payment fails, the Plan enters `PastDue` and receives a 14-day grace period beginning at the payment failure time.
2. The organization may correct its payment method or manually pay the outstanding invoice during the grace period.
3. If payment is still unsuccessful when the grace period ends, the Plan subscription is cancelled and paid-only access is removed.
4. Plan subscription invoices do not use a manual due date. They record `PastDueSince` and `GracePeriodEndDate` for payment-recovery tracking.
5. Monthly Plan invoices are created by Stripe Subscription billing and synchronized through Stripe webhooks. ClassLift does not run a separate monthly invoice-generation job.
6. Plan Trial timing and the transition from Trial to paid subscription are owned by Stripe Subscription. ClassLift does not independently activate expired Plan Trials through a daily billing job.
7. The 30-day Stripe Trial applies only to an organization's first Plan subscription. Changing an existing Plan does not start a new Trial and uses the normal paid Subscription flow.
8. Each Add-on has its own 30-day Stripe Trial eligibility. The first purchase of a specific Add-on by an organization receives a 30-day Trial, even if the organization has previously purchased a different Add-on or has an existing Plan subscription.
9. A subsequent purchase of the same Add-on does not receive another Trial. Trial eligibility is based on the organization's historical subscription record for that Add-on, including cancelled or expired subscriptions.
10. Plan changes must be completed through Stripe Checkout. The platform must not activate or switch a Plan by directly changing only the local subscription record.
11. ClassLift Admin may assist an organization by creating a Stripe Checkout payment link, but the link is sent to an active organization administrator, who enters the payment information and completes the payment. ClassLift Admin does not collect or enter the organization's card details.
12. When an organization administrator cancels voluntarily, active Plan and Add-on Stripe Subscriptions are scheduled to cancel at the end of the current paid billing period. When ClassLift Admin forcibly disables an organization, the active Plan and Add-on Stripe Subscriptions are cancelled immediately.
13. Plan and Add-on subscriptions are independent billing subscriptions. Cancelling a Plan does not require cancelling any Add-on, and cancelling a Plan must not automatically cancel Add-ons.
14. When an organization administrator cancels a subscription, Stripe is asked to cancel that specific subscription at the end of its current billing period. The local subscription remains usable until Stripe sends the corresponding deletion Webhook, after which the local status is updated and access is removed for that subscription.
15. An organization administrator can cancel an Add-on independently from the Plan and from other Add-ons. The Add-on cancellation action schedules only that Add-on for period-end cancellation and does not automatically cancel any other subscription.
16. The first cancellation phase is manually managed by ClassLift Admin for expired 14-day payment grace periods. The administrator may cancel the affected Plan independently; Add-ons are not automatically cancelled. Automatic bulk cancellation is deferred until a later phase.
17. ClassLift Admin must be able to see organizations whose overdue invoice Grace Period has ended. These organizations remain available for manual review and cancellation; the platform does not automatically cancel them in the first phase.

## Course registration messaging

1. After a participant is successfully registered in a course, Staff sees a success message using the organization's configured participant term and the wording "registered successfully".

## Feature settings

1. Platform owns the definition, entitlement, and business rules for Features. Management does not modify Feature data directly in the tenant database.
2. A Feature included in an organization's Plan is enabled by default unless the organization has an explicit setting for a configurable Feature.
3. Organization Feature Settings are applied generically: every configurable Feature returned by the Platform API can override the Plan default through its `IsEnabled` value. This is not limited to Student Schedule Request.
4. Management pages use the stable Feature key to show or hide the corresponding UI and server-side operation. Adding a new configurable Feature requires its Platform definition and the relevant page-specific UI rule, but does not require new generic Feature-setting loading logic in Management.
5. Local development may intentionally enable all Features so that Management can run without Platform entitlement data. Organization-level Feature setting behavior must be verified on a tenant environment with Platform integration configured.
6. The Coach Private Course Management feature controls whether Staff can select Coach as the scheduling owner when creating a Private course. When disabled, the Coach option is hidden from the Private scheduling-mode selector. Existing course scheduling and Coach permissions are unchanged. The feature must be defined by Platform and is enabled or disabled through the administrator's Feature Settings page.
7. Student Schedule Request is dependent on Coach Private Course Management. It is disabled by default and cannot be enabled in Feature Settings until Coach Private Course Management is enabled. If Coach Private Course Management is disabled, Student Schedule Request is treated as disabled.
8. In Feature Settings, the Student Schedule Request prerequisite notice is shown only while Coach Private Course Management is disabled. Once Coach Private Course Management is enabled, the notice is hidden.
9. The Self-Service Registration Cancellation feature controls whether a family may cancel its own pending course or activity registration from Confirmations. When disabled, the family-facing Cancel registration action is hidden and the server rejects direct cancellation requests; Staff registration-management deletion remains available.
10. Activity Management is a separately billable Feature Add-on. The three existing subscription Plans define eligibility to purchase the add-on; being on an eligible Plan does not by itself enable Activity Management.
11. An organization may use Activity Management only when both conditions are true: its active subscription Plan is eligible for the Activity Management add-on, and the organization has an active, paid Activity Management add-on subscription (or an explicitly supported trial/grace status).
12. The Activity Management add-on price, billing status, payment history, activation, renewal, cancellation, and grace period are owned by Platform/Billing. Management must enforce the resulting entitlement for Activity pages, registration, payment, and related server operations; it must not infer access from Plan membership alone.
13. Platform owns the Activity Management Feature definition and the mapping that marks the three existing Plans as eligible for the add-on. Management does not modify Feature or Plan data directly in the tenant database.
14. The Auto-confirm Paid Course Registration feature is an organization-level setting. When enabled, a Staff-recorded course fee explicitly marked Paid automatically confirms Group registrations and Staff-managed Private registrations; creating a registration or an unpaid fee record does not confirm it, and Coach-managed Private registrations are not affected. The feature is disabled by default unless enabled through the administrator's Feature Settings page.

## Group-course registration

1. A newly created Group-course registration remains pending until it is confirmed.
2. A participant may remove their own pending course registration from the Confirmations page before confirmation. The removal removes the pending registration, its unconfirmed session registrations, and its associated course fee record; confirmed or completed registrations are not removed by this action.
3. A parent must confirm a Group-course registration before the first Group session date begins, using the first session's local time zone. If the root registration is still unconfirmed at midnight (00:00) at the start of that date:
   - cancel the root registration;
   - cancel all of its non-terminal child-session registrations;
   - preserve Completed and Deleted session history; and
   - recalculate course availability when Max Capacity is configured.
3. When Staff changes the location of a Group master session, ClassLift copies the new location to every child session linked to that master session.
4. Before Staff can register a participant in a Group course, the number of Group master sessions whose status is Open or Completed must equal the course's Session Count exactly, unless the course has already started.
   - If the course has not started and the total is lower, registration is blocked and Staff is instructed to finish setting up the course sessions.
   - If at least one Group master session is already Completed, a mid-course registration is allowed even when the remaining session setup is incomplete; the participant is registered for the available Open sessions.
   - If the total is higher, registration is blocked because the course session data is inconsistent.
   - Canceled, Deleted, and child-session copies are not included in this count.
   - No registration, fee, balance, or child-session data is created when this validation fails.
5. In the Staff course-registration selector, a full Group course remains selectable and is labeled as full; the server still rejects the registration if capacity is reached.
6. When an organization uses staff-recorded course payments instead of online course payments, a Staff payment record marked as paid is treated as successful payment and automatically confirms the related pending Group registration. If sessions already exist, they become Scheduled; sessions added later also become Scheduled without another participant confirmation. Creating an unpaid payment record or payment instruction does not confirm the registration.

## Activity registration

1. An Activity Series has one of three schedule types: One-time, Recurring Schedule, or Ongoing / Add Sessions Manually.
2. An Ongoing Activity Series has no required total Session Count or recurrence rule. Staff creates each occurrence with **Add New Session**.
3. Every Activity Session is independent: it has its own date/time, registration roster, capacity, cost, and payment records. A participant may attend one or multiple Sessions and is not required to register for the entire series.
4. An Activity Session may have its own Staff contact. The Activity Series contact is an optional default or general series contact; a Session-level contact overrides it when provided.

5. Activity Series uses an active/inactive lifecycle rather than a Session status. Activity Sessions reuse the Group-course master-session statuses: Open, Closed, Completed, and Canceled.
6. When Staff creates an Activity Series, Active or Inactive must be selected explicitly. The system must not silently default a new Activity Series to Active.
7. Activity enrollment statuses are Registered, Confirmed, Completed, Canceled, and Deleted. Deleted preserves enrollment history without representing an active enrollment.
8. A participant may remove their own pending activity registration from the Confirmations page before confirmation. The removal removes the pending registration and its associated activity fee record; workflows that retain history mark the enrollment Deleted rather than treating it as an active enrollment.

## Activity completion

1. An Activity Session is considered ended when its scheduled start time plus its Scheduled Hours has passed. The background status updater then changes the Session and its Confirmed participant registrations to Completed. The Activity Series remains active or inactive independently.
2. Activity Series creation requires series information. Session creation requires the Session's capacity, cost, time zone, scheduled date, scheduled hours, contact, and registration status.

## Canceled activities and refunds

1. When Staff cancels an Activity, all active registrations with status Registered, Confirmed, or Scheduled become Canceled.
2. When Credit Tracking is enabled, each canceled registration with a paid Fee receives one balance refund using the Fee's original Total Cost. The Fee record remains unchanged, and the refund is recorded in child balance history. Unpaid registrations are canceled without a refund.

## Course completion and reporting

1. Fixed-session Group and private sessions are completed automatically after their scheduled end time.
2. Private sessions without a fixed Session Count are completed manually by the coach using actual hours.
3. Standard course reports include completed child sessions that have Actual Hours recorded.
4. My Enrollment History returns only course sessions with status Completed. Canceled and OnLeave sessions are excluded.
5. The Enrollments History course table uses the organization's configured provider term instead of a fixed Coach heading.
6. Staff can view current Group-course schedules and participant attendance in a read-only page grouped by course and Session.
7. Progress report draft generation and approval are included with Standard Reporting and do not require the AI Enhancements feature.
8. The Staff Reports page and its report data endpoints require the Advanced Reporting feature.
9. The Payment Packages page and its package-management operations require the Credit Tracking feature. The Packages link remains visible, and organizations without the feature are informed that the Growth plan is required for Packages and Credit functionality.
10. In Courses List, Registered counts each participant once per course if their course registration is Registered, Confirmed, or Completed. The linked roster includes the same participants and displays their registration status. Individual sessions do not count toward this total.

## Student progress

1. Student Progress does not use numeric scores or ratings.
2. Administrators can configure progress indicators or observation areas. After each lesson, the Coach records a qualitative progress update and a short summary.
3. The Teacher Note for each completed session is used to record the participant's qualitative progress and lesson summary; Student Progress does not require a separate per-session progress record.
4. Teacher Note is visible to the participant/family. Before a session, it may be used for schedule-change communication or lesson preparation. After a session, it may be used for a lesson summary and homework reminders.
5. Progress observation dimensions are configured separately by each organization and are not shared across organizations.
6. Deactivating an observation dimension prevents future use but does not delete or hide historical progress records that used it.
7. After a session, the Coach must remove or replace Teacher Note content that is unrelated to the lesson or participant progress, such as completed scheduling or preparation communication. A post-session summary is optional.
8. The participant/family can edit or clear their own note on a completed session from My Progress. My Note may contain a question or comment about the class for the Coach's preparation for the next lesson; outdated schedule or preparation messages may be removed. This applies to both Private and Group courses.
9. Generating a progress report draft must preserve the existing Teacher Note. The generated draft is appended after the existing note with a visible separator line; it must not overwrite the existing note.
9. Each valid Private or Group child session may have one current AI-assisted progress-report draft. The Coach supplies the observations, reviews and may edit the generated wording, and must explicitly approve it before it is saved as the family-visible Teacher Note. Unapproved drafts are never shown to the participant/family.
10. Canceled and Deleted sessions cannot generate a progress-report draft. Generating or regenerating a draft must not change the session status, hours, attendance, or financial records.
11. AI-assisted progress-report drafting is a Pro-plan feature. Organizations without the AI feature entitlement may continue to write and edit Teacher Notes manually, but cannot generate AI-assisted drafts. The entitlement must be enforced in both the user interface and the server-side workflow.

## Scheduling new course sessions

1. When Staff schedules a Group or Private session, or a Coach schedules a Private session, the page shows a date-field error as soon as the selected start time is in the past or is no later than the current time. The check uses the selected Event Time Zone and runs again when that time zone changes. The server also checks the start time on submission.

## Canceled course sessions

1. When Staff cancels a Group course session, the affected child sessions are canceled as part of the same operation.
   - A Group session with no active participant registrations is deleted instead of canceled. Its Edit dialog does not offer Canceled status; the server also rejects a cancellation request for that unused session.
   - Scheduled Hours is read-only in the Manage Group Sessions Edit dialog. A replacement session created through that dialog uses the original session's Scheduled Hours.
2. The canceled session's Actions must let Staff explicitly choose either Create Replacement or Refund Session Cost; the system must not automatically perform either choice.
3. A replacement session is created with a new future schedule and follows the normal Group-session registration process.
4. If Staff chooses Refund Session Cost, the system credits each affected participant's course balance by that course's Session Cost and records the canceled session and participant session in the balance history. A refund cannot be applied twice to the same participant session.
5. Refund Session Cost is available only when the tenant's plan includes Credit Tracking (Balance). If the plan does not include it, Staff must create a replacement session; the refund operation is hidden in the page and rejected by the server.
6. When Staff chooses Refund Session Cost instead of creating a replacement, the course's final Session Count is reduced by one. Creating a replacement does not reduce Session Count. The reduction is applied only once with the refund operation.
7. When Staff creates a replacement for a canceled Group session, the cancellation Staff Note and replacement Staff Note are entered separately. Each note is saved only to the corresponding session workflow.
8. Only active courses are shown to Coaches. The Staff course selector and the server use the course's IsActive flag to determine whether registration is open. Completing a Group course sets IsActive to false. A Group course reaching Max Capacity stops new registrations but remains active and visible until the course ends or Staff deactivates it.
9. Group courses use exactly three statuses: Active, Inactive, and Completed. Active and Inactive represent whether new registration is allowed; both mean the course is still in progress. A Completed course is closed to new registrations.
10. A Group course may be created or manually changed only to Active or Inactive. The system marks it Completed only when the course has a positive Session Count, the number of scheduled Group sessions equals that count exactly, and every one of those sessions is Completed. Canceled and Deleted sessions are excluded from these checks. A Completed course cannot be reopened; a new course must be created instead. Participant session history is preserved.
11. When a Group course is Completed, every Confirmed course registration becomes Completed regardless of how many sessions that participant completed. Pending and canceled registrations follow their existing rules. Individual session statuses and attendance are preserved.
12. Staff session deletion uses separate confirmation displays for Private and Group courses. A Private-session confirmation shows the participant's name using the configured Participant terminology; a Group-session confirmation does not show a participant name.

## Private-course scheduling

0. Each Private course must have a scheduling owner explicitly selected by Staff: either Staff or Coach. There is no default owner. The selected owner schedules both the session time and location; the other role cannot create sessions for that course. A Private course with no valid owner cannot create sessions. Group-course scheduling remains Staff-managed.
   - The scheduling owner is selected when the Private course is created. Edit Course displays the current owner as read-only and cannot change it. Group courses do not display Private Course Scheduling.
   - When Staff is the scheduling owner, Coach Manage Class labels the Schedules action as View. The Coach cannot add, edit, or remove session schedule details, but can update the Provider Note for a session.
   - Manage Private Sessions offers an Edit action for active Staff-managed Private sessions. Its Private-specific editor displays Participant, Date, Start Time, End Time, and Status as read-only information, using configured Participant terminology and the user's time zone. Only Location and Staff Note can be changed; Status is preserved by the server.
   - When Staff adds a session for a Registered root registration, the new session is Registered. When Staff adds a session for a Confirmed root registration, the new session is Scheduled. Confirming the root registration changes all of its Registered sessions to Scheduled.
   - When Staff deletes a session, the root registration status controls the result. A session under a Registered root is permanently removed. A session under a Confirmed root is retained and its Status changes to Deleted.
   - Manage Private Sessions includes future sessions whose Status is Deleted. These rows remain visible as read-only history and do not offer Edit or Delete actions; past Deleted sessions are not included in the upcoming table.

1. On Coach Manage Schedules, a Private course session whose status is RequestToReschedule does not show the Edit action. The Coach may still use Remove, subject to the existing removal rules.
2. A Provider Note containing non-whitespace text is required before a Coach can update or remove a Private course session. The displayed Provider term comes from the organization's terminology settings, and the rule is enforced by both the Manage Schedules page and the server.
3. Coach Manage Schedules displays both Provider Note and Participant Note labels using the organization's configured terminology rather than fixed Coach or Child wording.
4. Coach View Enrollments uses the organization's configured Provider and Participant terminology in its note table headings.
5. Staff Manage Private Sessions displays each session's Participant Note, using the organization's configured Participant terminology in the column heading.
6. In Coach Manage Enrollments, entering Actual Hours as 0 removes the scheduled session. This removal workflow must not deduct Token balance.
7. In Coach Manage Enrollments, a Coach can edit and save the Provider Note for a completed session.
8. Each Student + Private Course has one ongoing Schedule Request, stored in the Management tenant database rather than the Platform database. It records a scheduling preference and does not automatically create Sessions.
8. The Student may create or update their own Schedule Request only for a Coach-managed Private Course when sessions remain available to schedule. Staff-managed Private Courses never display Edit My Preference or the Schedule Request form, and the server rejects direct preference updates for them. The request may include the preferred number of sessions per week, available weekdays, available time ranges, and other scheduling notes, including a note that the participant does not want to schedule sessions for a period of time. It has no start date or expiry date.
9. For a Coach-managed Private course with a finite Session Count, the Student sees how many sessions remain available to schedule. The Student can view and edit the Schedule Request only while at least one session remains available to schedule. When no sessions remain, the Schedule Request is not shown to the Student.
10. The preferred sessions per week is only a scheduling preference. It is not a request for a specific number of Sessions and is not limited by the remaining-session count.
11. When the Student Schedule Request Feature is enabled, Coaches can view the Student's Schedule Request for a Private Course, including its preferred sessions per week, availability, notes, and last-updated time, only while at least one session remains available to schedule. When the Feature is disabled or no sessions remain, the Schedule Request is hidden from both the Student and the Coach. Coaches cannot edit the request.
12. The Schedule Request is limited to 2,000 characters and stores a dedicated UpdatedAt timestamp so the Coach can see how current it is.
13. Unlimited Private courses do not display a remaining-session count. The rule for when an unlimited-course Schedule Request should stop being displayed remains open.
14. The Student Schedule Request form must explain that the information is a long-term scheduling preference and does not automatically book a specific Session. The form must provide an example link or help control that demonstrates common ways to write the preference, including regular weekly availability, flexible availability, a temporary pause, changing availability, and important time restrictions.

15. On Coach Manage Schedules, Parent/Guardian contact information is shown only when the organization has enabled its parent/guardian support setting. Otherwise, the participant's own Core Information contact details are shown. Missing contact values display as `N/A`.
16. Before creating a course Session, ClassLift checks whether the assigned Provider has another non-canceled, non-deleted Session whose time overlaps the proposed start and end time. For a recurring request, every occurrence is checked before any Session is saved. If one occurrence conflicts, or occurrences within the proposed series overlap each other, the entire series is rejected and no Session from that request is created. This applies to Group, Staff-managed Private, and Coach-managed Private scheduling.
   - The time-conflict message uses the organization's configured singular Provider terminology instead of a hard-coded role name.

## Participant schedule display

1. Upcoming Coach-managed Private-course schedules include Scheduled, RequestToReschedule, and Deleted sessions. Upcoming Staff-managed Private-course schedules include Scheduled, RequestToLeave, RequestToReschedule, OnLeave, and Deleted sessions so existing session history remains visible.
   - For a Coach-managed Private course, the participant may request to reschedule a session.
   - For a Staff-managed Private course, the participant cannot change the session Status, including requesting to leave or requesting to reschedule. The Status is displayed read-only; the participant may still update My Note.
2. Upcoming Group-course schedules include only Scheduled, RequestToLeave, OnLeave, and Canceled sessions.
3. In the participant's Group-course schedule, Staff Note and the Provider Note are displayed as separate columns, with the Provider Note immediately to the right of Staff Note. The Provider Note heading uses the organization's configured Provider terminology on both Private- and Group-course schedules.
4. The participant's Group-course schedule does not display a My Note column.
5. A confirmed course is shown on the participant's Schedules page with its basic course information even when it has no upcoming sessions scheduled yet.
6. Upcoming activity schedules on the participant's My Schedule page include only confirmed activity enrollments with a future activity session. Registered activity enrollments remain on Confirmations and are not shown as scheduled activities.

## Accounts and user manual

1. Coaches can maintain their chosen name, contact details, city, address, status, and photo consent from Account Settings. The coach address is used only for tax documents and formal document delivery. Member ID and bank payment details remain Staff-managed. Blank optional values clear the corresponding details.
2. In Child/MoreInfo under Core Member Information, the field for the participant's primary learning or diagnostic information is labeled `Primary Diagnosis` for Therapy organizations and `Learning Profile` for all other organization types. The stored information and editing workflow are unchanged.
3. When Staff adds an administrator, Phone and WeChat are optional. Name, email, and password are required and are prompted in the Add Administrator form before submission; failed submissions preserve the values already entered.
4. On the Coach List, each Provider Member ID links to that Provider's Calendar for Staff and Admin users. A Coach accessing the Calendar continues to see only their own schedule, even if another Coach ID is supplied in the URL.
5. On the Child List, each Participant Member ID links to that Participant's Calendar for Staff and Admin users. A Child accessing the Calendar continues to see only their own schedule, even if another Child ID is supplied in the URL.
6. ClassLift keeps course operations and their directly related financial workflows with the Staff role. Staff who manage attendance, course registration, withdrawals, refunds, balances, and related financial records may complete that workflow without transferring the task to a separate Finance role.
7. Bank, Transit, and Account details remain restricted sensitive information. They are not part of the ordinary Coach self-service profile and should be visible only to Admin or specifically authorized Staff.

## Payments and balance history

1. When a course or activity registration has a fee of zero, its fee record is marked paid and its description is `Free registration — no payment is required.`.

2. Payment records are financial audit records. Staff must not delete them; the payment list does not offer a Remove action, and the server rejects deletion requests.
3. A participant's balance continues to use the balance snapshot created by each balance transaction. Since the system has not entered formal use, historical balance repair is not part of this rule.
4. Staff balance adjustments require only an amount and remarks. Screenshot upload is not required.
5. Staff may add a Direct Payment for a course or activity only after the participant's registration is Confirmed. The payment form warns Staff and disables Add Payment until confirmation.
6. For a Token Payment, Staff may select an active administrator-defined package or Custom Package. A fixed package always uses its configured amount; Custom Package requires Staff to enter an amount greater than zero and does not add an item to the administrator's package catalog.
7. In a participant's Registration History, a course registration whose status is Registered and whose fee is already paid cannot be removed. Staff may confirm it on the participant's behalf. Confirming a Group course changes that participant's Registered session copies to Scheduled. Confirming a Staff-managed Private course changes the Registered sessions linked to that root registration to Scheduled.
8. In a participant's Registration History, the Sessions column provides Manage for Group courses and Staff-managed Private courses. A Staff-managed Private-course link opens that course's Manage Private Sessions page with the participant ID in the URL. The page continues to show all participants' sessions and highlights the selected participant's rows. Coach-managed Private courses do not show this link.
9. The Private-course View Progress dialog in Registration History displays sessions whose Status is Scheduled, Completed, Deleted, or RequestToReschedule, ordered by scheduled date. It labels Provider Note and Participant Note with the organization's configured singular terminology instead of fixed role names.
10. When an administrator creates or edits a payment package, Description is optional. The package form labels it as optional and accepts a blank value.

1. Parents use one shared account for the participant portal rather than separate parent accounts.
2. The initial user manual will be written in English.
3. The initial user manual will be one combined manual covering all roles.
4. An administrator can configure one reply-to email address and one notification recipient email address for their organization. ClassLift sends from a platform-controlled, SMTP-verified address and directs recipient replies to the organization's reply-to address.
5. After authentication, a user who followed a protected ClassLift link returns to that same local page. Missing, invalid, or external return destinations fall back to the ClassLift home page.

## Excel import

1. Staff can import Coach and Child records from Excel into the related user and profile records.
2. The `provinces` table and the `cities` table each include a default record named `Unknown`; the default city belongs to the default province.
3. During Coach or Child import, a blank City value or a City value that does not match an existing city is assigned to `Unknown`.
4. Coach Excel import may leave Specialty blank. Staff can add or change the Coach's Specialty later from the Coach management page. When supplied, comma-separated Specialty names are matched to existing Specialty records.
5. Coach and Child Excel imports do not require Password. The system assigns the default initial password `hello123!`. Child Excel imports do not require HasOAP; imported children default to HasOAP enabled.
6. When Staff adds a Coach or Child manually, the system assigns the default initial password `hello123!`; the password is displayed but cannot be changed on the Add page.

## Email notifications

1. After Staff successfully registers a participant in a course, ClassLift emails the family's shared participant-portal address and asks the family to confirm the registration.
   - The email links directly to the participant Confirmations page.
   - Registration, fee, and Group child-session records must all be created before delivery is attempted.
   - Missing recipients or email-delivery failures do not roll back the registration; Staff sees a warning instead.
2. When a private course is confirmed, ClassLift sends separate notifications to:
   - the organization's configured notification recipient email address; and
   - the coach assigned to that private course.
   - Each recipient receives a link appropriate to their role.
   - A missing recipient or delivery failure does not roll back the confirmation; the family sees a warning.
3. When a Group course is confirmed, ClassLift notifies the organization's configured notification recipient email address.
   - The confirmation workflow must complete successfully before delivery is attempted.
   - A missing recipient or delivery failure does not roll back the confirmation; the family sees a warning.
4. When an activity is confirmed, ClassLift notifies the organization's configured notification recipient email address.
   - The activity and fee workflow must complete successfully before delivery is attempted.
   - A missing recipient or delivery failure does not roll back the confirmation; the family sees a warning.
5. After Staff successfully updates a Group course session, ClassLift sends one notification to each affected family's shared participant-portal email address, deduplicated by email address.
   - The database update completes before notification delivery is attempted.
   - A missing recipient or email-delivery failure does not roll back the session update; Staff sees a warning instead.
   - When Staff changes the session status to Canceled, the email subject and content must clearly identify the session as canceled.
   - When Staff Note contains text, the updated-session email includes it in both HTML and plain-text content.
6. After Staff successfully creates one or more Group course sessions, ClassLift sends one notification email per affected shared family email address.
   - All sessions created by the same recurring-session request are summarized in that single family email.
   - Notification delivery begins only after every requested session creation has reported success.
   - Missing recipients or email-delivery failures do not roll back created sessions; Staff sees a warning instead.
7. After a Coach successfully creates one or more Private course sessions, ClassLift sends one email to the family's shared participant-portal address.
   - Sessions created by the same recurring-session request are summarized in one email.
8. After a Coach successfully updates, deletes, or completes a Private course session, ClassLift sends a corresponding notification to the family's shared participant-portal address.
   - The business operation completes before notification delivery is attempted.
   - Missing recipients or email-delivery failures do not roll back the session action; the Coach sees a warning instead.
   - A completion email includes the actual hours, and all session-action emails link to the participant Schedules page.
9. After Staff successfully creates one or more sessions for a Staff-managed Private course, ClassLift sends one email to the family's shared participant-portal address.
   - All sessions created by the same recurring-session request are summarized in that single email.
   - Delivery begins only after the complete session series has been saved successfully.
   - Missing recipients or email-delivery failures do not roll back created sessions; Staff sees a warning instead.
10. When Staff deletes a Staff-managed Private-course session, an unconfirmed session that is permanently removed does not send an email. A confirmed session that changes to Deleted sends one deletion email to the family's shared participant-portal address.
   - The delete operation completes before notification delivery is attempted.
   - A missing recipient or delivery failure does not roll back the Deleted status; Staff sees a warning instead.
11. After a family successfully submits or changes a course-session request, ClassLift sends one notification for that submitted course form.
   - Private-course requests go to the assigned Coach and link to that registration's Coach schedule page.
   - Group-course requests go to the organization's configured notification recipient and link to Staff's session-registration page.
   - The email identifies the participant, course, request type, affected session time, and family note.
   - Saving the request completes before email delivery is attempted; delivery failure does not roll back the saved request and the family sees a warning.

12. On the Coach Course Attendance page, a Coach Note entered for a session is synchronized to the session's root record and all registered-student session records, so the same note is visible at both levels.

## Authentication and landing page

- After a successful login, Admin, Staff, Coach, Parent, and Child accounts all open the shared Home/Index page. Role-specific pages remain available through navigation after login.
- If an organization has not configured a Home page URL, its Home/Index page uses the generated general ClassList website at `https://courses.roboturtle.ca/`. An organization that has saved its own Home page URL continues to use that URL.

## Open questions

- For Student Progress, decide which non-numeric status options are available for an observation dimension, if structured statuses are added.
- For Student Progress, decide whether Coaches need a separate internal-only note field. The AI-assisted report draft itself is not family-visible until approved.
- Subscription event recording is temporarily paused while the Stripe subscription lifecycle event model is redesigned. Existing `subscription_events` history is retained and must not be treated as complete until the redesign is implemented.
