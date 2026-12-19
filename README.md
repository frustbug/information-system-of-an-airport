# Information System of an Airport

A cross-platform desktop application built in **C# (.NET 10)** with **Avalonia UI** to automate airport operations from flight planning to departure. Created as a 2026 BSU School of Business course paper (Yan Zice, Group 553).

## Overview

The system models and enforces operational rules across the full flight lifecycle—scheduling, ticketing, check-in with baggage fees, boarding, offloading, departure validation, and reporting—without requiring a database server or commercial license.

## Tech Stack

- **Language & Runtime:** C# on .NET 10
- **UI Framework:** Avalonia UI (Windows, macOS, Linux)
- **In-Memory Data Model:** ADO.NET `DataSet` (`AirportDataSet`)
- **Storage:** Local XML file (`airport.xml`), loaded on startup and saved via `File → Save`
- **Queries & Validation:** LINQ queries for reporting and automated operational checks

## Data Model

The relational schema uses **8 tables** in third normal form with **7 one-to-many relationships** (cascade delete for baggage rows linked to a ticket; parent records cannot be deleted while referenced; `FlightNumber + ScheduledTime` is unique):

- `Airline` (`AirlineID` PK)
- `Aircraft` (`AircraftID` PK, `AirlineID` FK)
- `Destination` (`DestinationID` PK)
- `Gate` (`GateID` PK)
- `Flight` (`FlightID` PK, `AircraftID` FK, `DestinationID` FK, `GateID` FK)
- `Ticket` (`TicketID` PK, `FlightID` FK, `PassengerID` FK)
- `Passenger` (`PassengerID` PK)
- `Baggage` (`BaggageID` PK, `TicketID` FK)

## Core Features & Business Rules

- **Flight Board & Scheduling**
  - Daily flight overview with status highlighting (delayed, cancelled, finished/arrived or departed) and flight card access.
  - Enforces gate spacing ($\pm 60$ min) and aircraft turnaround buffers ($\pm 120$ min).
  - Supports delays, cancellations, and arrival/departure status updates.
- **Ticket Sales**
  - Prevents overselling and overlapping passenger flights within 3 hours.
  - Business class pricing calculated at $2.5\times$ base price.
- **Check-In & Baggage**
  - Active window from 24 hours to 40 minutes before departure.
  - Enforces a 32 kg per-bag limit, assigns bag tags, and computes extra/overweight fees (e.g., free allowances for Economy/Business with surcharge rules for extra bags and excess weight).
- **Boarding & Departure**
  - Transitions passengers from `Booked` → `Checked in` → `Boarded`.
  - Supports offloading absent passengers together with their baggage.
  - Blocks departure if checked-in passengers remain unboarded; marks remaining unboarded bookings appropriately on departure.
- **Reports (LINQ)**
  - 6 reports: load factor, revenue, destinations, gates, punctuality, and baggage.
- **Automated Checks**
  - Covers gates, aircraft, sales, check-in, baggage fees, departure, reports, and XML persistence (18 checks in the course paper test suite).

## Getting Started

> Exact `.csproj` paths, CLI flags, and sample data files depend on your repository layout.

1. Install the **.NET 10 SDK**.
2. Clone the repository:
   ```bash
   git c[(https://github.com/frustbug/information-system-of-an-airport.git)]
   cd <information-system-of-an-airport>
