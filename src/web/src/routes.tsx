import { Navigate, type RouteObject } from "react-router";

import { Layout } from "./components/Layout";
import { DatabaseFormPage } from "./pages/DatabaseFormPage";
import { DatabasePage } from "./pages/DatabasePage";
import { DatabasesPage } from "./pages/DatabasesPage";
import { EnvironmentsPage } from "./pages/EnvironmentsPage";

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
      { path: "*", element: <Navigate to="/databases" replace /> },
    ],
  },
];
