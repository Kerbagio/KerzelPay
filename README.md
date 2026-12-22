# Kerzel Pay

A money transfer web app built with ASP.NET Core MVC for the **Dynamic Web** course at USJ, INCI 2026.

Customers send money to another account or to a phone number. When it goes to a phone number, the recipient collects the cash from an agent.

![Home page of Kerzel Pay](docs/screenshots/home.png)

| Transfers | Receipt |
|---|---|
| ![List of a customer's transfers and their status](docs/screenshots/transfers.png) | ![Receipt of a transfer from dollars to euros](docs/screenshots/receipt.png) |
| **Agent map** | **Admin dashboard** |
| ![Map with the approved agents around Beirut](docs/screenshots/map.jpg) | ![Admin dashboard with totals and two charts](docs/screenshots/admin.png) |

The pictures show demo data. Map © OpenStreetMap contributors.

## Team
- **Anthony Kerbage**
- **Yorgo Moukarzel**

## Tech Stack
- ASP.NET Core MVC (.NET 9)
- Entity Framework Core (Code-First)
- SQL Server (Express)
- ASP.NET Core Identity
- Repository Pattern + Dependency Injection
- REST API with JWT, documented with Swagger
- Stripe (payment gateway)
- Leaflet.js (agent map) and Chart.js (admin charts)

## Features
### User
- Register / Login (email or Google)
- Multi-currency accounts (USD, EUR, GBP, LBP) with unique serial numbers
- Stripe top-ups (test mode)
- Beneficiaries management
- Account-to-account transfers + OMT-style transfers (by mobile, collected in cash at an agent)
- Automatic currency conversion, with European Central Bank rates for EUR and GBP
- Unique tracking numbers that anyone can look up without logging in
- Transaction history + printable receipts
- Notifications in the app and by email
- Reviews and ratings
- Interactive map of all agents
- Fee and exchange rate calculator
- Light and dark mode

### Agent
- Register as a local partner store (admin approval)
- Manage cash-in / cash-out operations, with an ID check at pickup
- Track commissions
- Manage hours and location

### Admin
- Approve, reject or suspend agents
- Manage commission structures
- Manage currencies and exchange rates
- Manage users and their roles
- Dashboard with charts, and CSV export of all transfers

## Getting Started

### Prerequisites
- .NET 9 SDK
- SQL Server (Express or full) + SSMS
- Visual Studio 2022 (17.12+)

### Setup
1. Clone the repo
```bash
   git clone https://github.com/Kerbagio/KerzelPay.git
```
2. Update the connection string in `appsettings.json` to match your SQL Server instance.
3. In **Package Manager Console**:
```powershell
   Update-Database
```
4. Press **F5** to run.

### Keys (optional)
The app runs without any keys. To turn on one of the features below, right-click the project in Visual Studio,
choose **Manage User Secrets** and add its keys there. Never put them in a file in this repo.

| Keys | Without them |
|------|--------------|
| `Authentication:Google:ClientId`, `Authentication:Google:ClientSecret` | There is no Google button |
| `Stripe:SecretKey` | Card top-ups are refused |
| `Stripe:WebhookSecret` | A card payment is added only if the customer comes back to the site after paying |
| `Email:FromEmail`, `Email:Username`, `Email:Password` | No emails are sent |
| `Jwt:Key` (at least 32 characters), `Jwt:Issuer`, `Jwt:Audience` | Logging in to the REST API fails |

### REST API
In Development, `/swagger` lists the endpoints and lets you try them.

### Chatbot
The assistant has no API key of its own. Each visitor pastes their own Google Gemini key
([create one here](https://aistudio.google.com/apikey)) in the chat window. The key stays in that browser tab,
is sent with each message, and is never saved or logged by the server.

### Demo accounts (your PC only)
These are created only when the app runs in Development, which is what **F5** does.

| Role  | Email                  | Password   |
|-------|------------------------|------------|
| Admin | admin@kerzelpay.com    | Admin@123  |
| User  | user@kerzelpay.com     | User@123   |
| Agent | agent1@kerzelpay.com   | Agent@123  |

### Going live
The demo passwords above are public, so they never work outside Development. Choose your own admin password
and give it to the server as an environment variable named `Seed__AdminPassword`. Never put it in a file in this repo.

The admin account is created with that password the first time the app starts. Until it's set, nobody can log in as admin.

For card top-ups, add a webhook in the Stripe dashboard that sends `checkout.session.completed` and
`checkout.session.async_payment_succeeded` to `https://your-site/api/stripe/webhook`. Give its signing secret to the server as
`Stripe__WebhookSecret`.

## Project Timeline
Kickoff: 17/03/2026 — Presentation: last 2 sessions.

## License
Academic project — USJ INCI 2026.
