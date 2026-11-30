from docx import Document
from docx.enum.section import WD_SECTION
from docx.enum.text import WD_ALIGN_PARAGRAPH
from docx.shared import Inches, Pt, RGBColor
from docx.oxml import OxmlElement
from docx.oxml.ns import qn

output = r"C:\Users\yulan\source2\repos\classlift\classlift_platform\ClassLift_Billing_Code_Structure.docx"
doc = Document()
section = doc.sections[0]
section.top_margin = Inches(0.7)
section.bottom_margin = Inches(0.7)
section.left_margin = Inches(0.8)
section.right_margin = Inches(0.8)

styles = doc.styles
styles["Normal"].font.name = "Aptos"
styles["Normal"]._element.rPr.rFonts.set(qn("w:eastAsia"), "Aptos")
styles["Normal"].font.size = Pt(10.5)
styles["Normal"].paragraph_format.space_after = Pt(6)

for name, size in (("Title", 22), ("Heading 1", 15), ("Heading 2", 12)):
    style = styles[name]
    style.font.name = "Aptos Display" if name == "Title" else "Aptos"
    style._element.rPr.rFonts.set(qn("w:eastAsia"), style.font.name)
    style.font.size = Pt(size)
    style.font.bold = True
    style.font.color.rgb = RGBColor(0, 0, 0)

title = doc.add_paragraph(style="Title")
title.add_run("ClassLift Billing Code Structure")
subtitle = doc.add_paragraph()
subtitle.alignment = WD_ALIGN_PARAGRAPH.LEFT
run = subtitle.add_run("Current structure and safe cleanup plan")
run.italic = True
run.font.color.rgb = RGBColor(89, 89, 89)

doc.add_paragraph(
    "This document records the current structure of the ClassLift Billing application and establishes a low-risk reference for future cleanup. The current baseline is preserved: no files were moved and no runtime behavior was changed as part of this documentation step."
)

doc.add_heading("Main application structure", level=1)
structure = [
    ("Configuration", "Application and Stripe configuration objects"),
    ("Constants", "Shared constants and authorization identifiers"),
    ("Controllers", "HTTP endpoints and MVC request orchestration"),
    ("Data", "EF Core DbContext and database configuration"),
    ("Filters", "MVC filters"),
    ("Interfaces", "Service and infrastructure contracts"),
    ("Migrations", "EF Core database migrations and model snapshot"),
    ("Models", "Database entities and domain records"),
    ("Pages", "Razor Pages and shared page layout"),
    ("Services/Billing", "Billing, invoice, payment, and organization rules"),
    ("Services/Integrations", "Stripe and external integration code"),
    ("Services/Jobs", "Background billing and scheduled jobs"),
    ("Services/Notifications", "Notification services"),
    ("Services/Provisioning", "Tenant and database provisioning"),
    ("TenantScripts", "SQL scripts for tenant databases"),
    ("ViewModels", "MVC and Razor view-specific data models"),
    ("Views", "MVC Razor views grouped by controller or page area"),
    ("wwwroot", "CSS, JavaScript, and frontend libraries"),
]
table = doc.add_table(rows=1, cols=2)
table.style = "Table Grid"
table.rows[0].cells[0].text = "Location"
table.rows[0].cells[1].text = "Responsibility"
for location, responsibility in structure:
    cells = table.add_row().cells
    cells[0].text = location
    cells[1].text = responsibility
for cell in table.rows[0].cells:
    for paragraph in cell.paragraphs:
        for run in paragraph.runs:
            run.bold = True
            run.font.color.rgb = RGBColor(255, 255, 255)
    tcPr = cell._tc.get_or_add_tcPr()
    shd = OxmlElement("w:shd")
    shd.set(qn("w:fill"), "343A40")
    tcPr.append(shd)

doc.add_heading("Responsibility guidelines", level=1)
guidelines = [
    "Controllers should coordinate requests, authorization, validation, service calls, and responses. Business rules should live in services.",
    "Services/Billing owns application billing rules and local persistence workflows.",
    "Services/Integrations owns Stripe API calls and webhook translation.",
    "Models represent persisted data; ViewModels represent data needed by a specific page or form.",
    "Data and Migrations define the EF Core persistence boundary.",
    "Views should contain presentation logic only. Reusable presentation pieces can later be extracted into partial views.",
    "wwwroot/css/site.css is the shared styling location for common and clearly scoped page styling.",
]
for item in guidelines:
    doc.add_paragraph(item, style="List Bullet")

doc.add_heading("Current verification baseline", level=1)
doc.add_paragraph("Checked on 2026-11-30:")
baseline = [
    "dotnet build Billing --no-restore succeeds with two existing nullable reference warnings.",
    "EF Core recognizes 20261130180200_AllowMultipleInvoicesPerBillingPeriod.",
    "EF Core could not determine which migrations are applied because the current local database connection reports an empty database name on localhost:3306. No database migration was applied during this check.",
    "No files were moved and no runtime behavior was intentionally changed by this documentation step.",
]
for item in baseline:
    doc.add_paragraph(item, style="List Bullet")

doc.add_heading("Safe cleanup order", level=1)
steps = [
    "Keep this structure document and update it when boundaries change.",
    "Move repeated CSS into the shared stylesheet.",
    "Extract repeated Razor markup into partial views.",
    "Reduce controller business logic by moving one workflow at a time into services.",
    "Split large services only after tests cover the affected workflows.",
    "Move files or namespaces only after each previous step builds and passes targeted verification.",
]
for index, item in enumerate(steps, 1):
    doc.add_paragraph(f"{index}. {item}")

footer = section.footer.paragraphs[0]
footer.alignment = WD_ALIGN_PARAGRAPH.RIGHT
footer.add_run("ClassLift Billing | Code structure reference").font.size = Pt(8)

doc.save(output)
print(output)
