# Refeitório

**A school cafeteria system in ASP.NET Core: students order and reserve meals, staff run the counter, admins manage the menu. Two projects, strict layers.**

<p align="center">
  <a href="https://github.com/netoaf/refeitorio/actions/workflows/ci.yml"><img src="https://github.com/netoaf/refeitorio/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/.NET_8-512BD4?logo=dotnet&logoColor=white" alt=".NET 8">
  <img src="https://img.shields.io/badge/C%23-239120?logo=csharp&logoColor=white" alt="C#">
  <img src="https://img.shields.io/badge/EF_Core-512BD4?logo=dotnet&logoColor=white" alt="EF Core">
  <img src="https://img.shields.io/badge/SQL_Server-CC2927?logo=microsoftsqlserver&logoColor=white" alt="SQL Server">
</p>

Built alone as a school project. The presentation layer never touches the database: it only talks to a Web API, which owns the business rules and the data.

<p align="center">
  <img src="docs/demo.gif" alt="A student signs in with a demo account, adds lunch items by category, pays from the cart and books a lunch on the weekly menu" width="720">
</p>

<p align="center"><sub>Recorded on a local demo database: a student signs in, adds three items, pays €9.80 and books a lunch later in the week; the balance goes from €25.00 to €12.45. <a href="docs/demo.mp4">Video</a>.</sub></p>

## The flow

<table>
  <tr>
    <td><img src="docs/catalogue.jpg" alt="Product catalogue with category chips, search, allergen tags and prices"></td>
    <td><img src="docs/cart.jpg" alt="Cart with quantity steppers, current balance, balance after paying and a pay button"></td>
    <td><img src="docs/weekly-menu.jpg" alt="Weekly menu with soup, main and dessert for each day and a reserved Tuesday"></td>
  </tr>
  <tr>
    <td align="center"><sub>1. Catalogue: categories, search, allergen filter</sub></td>
    <td align="center"><sub>2. Cart: see the balance before you pay</sub></td>
    <td align="center"><sub>3. Weekly menu: book or cancel a lunch</sub></td>
  </tr>
  <tr>
    <td><img src="docs/staff-orders.jpg" alt="Staff order queue with orders waiting for approval and orders ready to collect"></td>
    <td><img src="docs/admin-panel.jpg" alt="Admin panel with counts for students, products, pending orders and published menu days"></td>
    <td><img src="docs/admin-menu.jpg" alt="Admin form to create a menu day with soup, main and dessert selects, price and seats"></td>
  </tr>
  <tr>
    <td align="center"><sub>4. Staff: approve, then hand over at the counter</sub></td>
    <td align="center"><sub>5. Admin: what needs attention today</sub></td>
    <td align="center"><sub>6. Admin: build a menu day in one form</sub></td>
  </tr>
</table>

## Design

A light, readable interface with a pixel-art identity ("Cantina Pixel"). The pixel art does the decorating; the interface stays calm:

- One job per colour: green for actions, amber for money and pending, red for delete and errors, blue for information. Every text pair passes WCAG AA.
- The thick pixel frame and hard shadow are reserved for product cards, the main button and the balance/cart HUD. The pixel font is used only for the logo, page titles and the HUD.
- Product sprites share one scale. The background is an original illustration of a school canteen at late afternoon, generated with Canva for this app (95 KB WebP, 38 KB on phones).
- Phones get compact one-column product cards and one day of the menu at a time.
- Checked with axe (WCAG 2.1 AA) on 21 pages, desktop and phone: no violations. No interface text below 14 px (11 px for the pixel font, whose letters are taller), no control smaller than 24 px except checkboxes (20 px, with a clickable label), a "skip to content" link and a visible focus ring.
- Rejected along the way: a hand-drawn tile background that made the app look dated.

## Architecture

```mermaid
flowchart LR
    B[Browser] --> M[MVC app: Razor views and ViewModels]
    M -- HTTP --> A[Web API: controllers, DTOs, services, repositories]
    A --> D[(SQL Server: EF Core and migrations)]
```

| Project | Role |
|---|---|
| `refeitorio/` | ASP.NET Core MVC front end. No database access, ViewModels only. |
| `Refeitorio_API/` | Web API with services, repositories, domain models, DTOs and EF Core migrations. |
| `RefeitorioDB.sql` | Schema and demo seed data. |

Why it is split this way is explained in [`TECHNICAL_DECISIONS.md`](TECHNICAL_DECISIONS.md).

## What each role can do

| Role | Features |
|---|---|
| **Student** | Browse products with search and category filter, vegetarian flag, nutrition and allergens. Cart, orders and order history, favourites. Weekly menu and meal-ticket reservations. Profile and balance. |
| **Staff** | Manage products and categories. See incoming orders and order history. |
| **Admin** | Everything staff can do, plus accounts for every role (with starting balance) and the weekly menu. |

## Security choices

- Passwords are hashed with ASP.NET Core Identity `PasswordHasher`; no plain-text passwords in code or seed data.
- Checkout is one serializable database transaction: the balance debit, the order, the stock decrement and the cart clearing are saved together or not at all. Stock and balance are checked inside it, so stock never goes negative and a refused checkout changes nothing.
- Every MVC POST validates an anti-forgery token (global filter, with the token sent on form posts and `fetch` calls).
- Public registration always creates a Student. The client cannot choose its own role.
- Connection strings contain no credentials (Windows authentication).
- Known gap: the API itself does not yet require a token. See [`LIMITATIONS.md`](LIMITATIONS.md).

## Run it

Requires the .NET 8 SDK and SQL Server (Express or LocalDB). Full steps in [`SETUP.md`](SETUP.md).

```powershell
sqlcmd -S ".\SQLEXPRESS" -f 65001 -i RefeitorioDB.sql
dotnet run --project Refeitorio_API/WebApplication1   # https://localhost:7091
dotnet run --project refeitorio/refeitorio            # https://localhost:7073
```

With LocalDB instead of SQL Express, override the connection string with an environment variable, for example `ConnectionStrings__DefaultConnection="Server=(localdb)\MSSQLLocalDB;Database=RefeitorioDB;Trusted_Connection=True;TrustServerCertificate=True"`. The seeded weekly menu is dated January 2026, so add rows for the current week to see it filled.

Demo accounts (local only): `admin`, `student`, `func`, all with password `Demo-2026!`. These accounts exist only in the demo seed script. Delete them before any real deployment.

## Honest scope

A school project, built independently. The order, stock and balance logic is covered by 17 xUnit tests (`Refeitorio_API/WebApplication1.Tests`, run in CI); the transaction rollback path and the UI have no automated tests yet, the API has no authentication, and sessions live on the server. A production version would add token auth, a SQL Server integration test for the rollback path, and environment-based configuration. The CI workflow in this repository builds both solutions on every push.
