document.querySelectorAll("[data-validate-schedule-time]").forEach(form => {
    const scheduledAt = form.elements.namedItem("scheduledAt");
    const timeZone = form.elements.namedItem("scheduledTimeZoneId");
    const error = form.querySelector("#scheduledAtError");

    function validateScheduleTime() {
        // datetime-local stores wall-clock time in the event's time zone.
        const nextMinute = new Date((Math.floor(Date.now() / 60000) + 1) * 60000);
        const formatter = new Intl.DateTimeFormat("en-CA", {
            timeZone: timeZone.value,
            year: "numeric",
            month: "2-digit",
            day: "2-digit",
            hour: "2-digit",
            minute: "2-digit",
            hourCycle: "h23"
        });
        const { year, month, day, hour, minute } = Object.fromEntries(
            formatter.formatToParts(nextMinute).map(({ type, value }) => [type, value])
        );
        scheduledAt.min = `${year}-${month}-${day}T${hour}:${minute}`;

        const message = scheduledAt.validity.rangeUnderflow
            ? "Scheduled time must be in the future."
            : "";
        scheduledAt.setCustomValidity(message);
        scheduledAt.setAttribute("aria-invalid", String(Boolean(message)));
        if (error.textContent !== message) {
            error.textContent = message;
        }
    }

    scheduledAt.addEventListener("focus", validateScheduleTime);
    scheduledAt.addEventListener("input", validateScheduleTime);
    scheduledAt.addEventListener("change", validateScheduleTime);
    timeZone.addEventListener("change", validateScheduleTime);
    form.addEventListener("submit", event => {
        validateScheduleTime();
        if (!scheduledAt.reportValidity()) {
            event.preventDefault();
        }
    });
    window.addEventListener("pageshow", validateScheduleTime);
    validateScheduleTime();
});
