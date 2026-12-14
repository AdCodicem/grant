import { Navigate, type RouteObject } from "react-router";

import { Layout } from "./components/Layout";
import { ApprovalsPage } from "./pages/ApprovalsPage";
import { AuditRecordPage } from "./pages/AuditRecordPage";
import { AuditTrailPage } from "./pages/AuditTrailPage";
import { DatabaseFormPage } from "./pages/DatabaseFormPage";
import { DatabasePage } from "./pages/DatabasePage";
import { DatabasesPage } from "./pages/DatabasesPage";
import { EnvironmentsPage } from "./pages/EnvironmentsPage";
import { MyAccessPage } from "./pages/MyAccessPage";
import { MyActivityPage } from "./pages/MyActivityPage";
import { PoliciesPage } from "./pages/PoliciesPage";
import { RequestPage } from "./pages/RequestPage";

export const routes: RouteObject[] = [
  {
    element: <Layout />,
    children: [
      { index: true, element: <Navigate to="/databases" replace /> },
      { path: "databases", element: <DatabasesPage /> },
      { path: "databases/new", element: <DatabaseFormPage /> },
      { path: "databases/:id", element: <DatabasePage /> },
      { path: "databases/:id/edit", element: <DatabaseFormPage /> },
      { path: "environments", element: <EnvironmentsPage /> },
      { path: "access", element: <MyAccessPage /> },
      { path: "approvals", element: <ApprovalsPage /> },
      { path: "requests/:id", element: <RequestPage /> },
      { path: "policies", element: <PoliciesPage /> },
      { path: "audit", element: <AuditTrailPage /> },
      { path: "audit/:sequence", element: <AuditRecordPage /> },
      { path: "activity", element: <MyActivityPage /> },
      { path: "*", element: <Navigate to="/databases" replace /> },
    ],
  },
];
